using System.Text.Json.Nodes;
using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// A node: registered on an account with its key's hash, re-keyed when its name is registered again, its key revoked; up from
/// its first report (or one after it was lost), lost when the clock finds it silent past the bound. Stream key =
/// <see cref="NodeIds.Of"/> (the account and the name). Every guard is a silent no-op. The readings are recorded when what
/// placement reads changes and otherwise at most once a bound: a node reports every few seconds, and a report is not a fact
/// worth an event each time.
/// </summary>
public class Hosting : AggregateBase
{
    public const string Up = "up";
    public const string Lost = "lost";

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string _tenantId = string.Empty;
    private string? _keyHash;
    private readonly HashSet<string> _keysHeld = new(StringComparer.Ordinal);
    private string _state = string.Empty;
    private string? _capability;
    private DateTime _readingsAt;
    private bool Exists => _id.Length > 0;

    public Hosting()
    {
        RegisterTransition<NodeRegisteredV1>(Apply);
        RegisterTransition<NodeKeyReplacedV1>(Apply);
        RegisterTransition<NodeKeyRevokedV1>(Apply);
        RegisterTransition<NodeReadingsReportedV1>(Apply);
        RegisterTransition<NodeStateChangedV1>(Apply);
    }

    public static Hosting Create() => new();

    private void Apply(NodeRegisteredV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _keyHash = evt.KeyHash;
        _keysHeld.Add(evt.KeyHash);
    }

    private void Apply(NodeKeyReplacedV1 evt)
    {
        _keyHash = evt.KeyHash;
        _keysHeld.Add(evt.KeyHash);
    }

    private void Apply(NodeKeyRevokedV1 evt) => _keyHash = null;

    private void Apply(NodeReadingsReportedV1 evt)
    {
        _capability = Placement.Capability(evt.Driver, JsonNode.Parse(evt.Devices) as JsonArray ?? []);
        _readingsAt = evt.ObservedAt;
    }

    private void Apply(NodeStateChangedV1 evt) => _state = evt.State;

    /// <summary>
    /// Registers the node, or hands a registered one the fresh key: the key it held stops opening anything. A hash this node ever
    /// held adds nothing, so a redelivered registration never brings back a key replaced or revoked since.
    /// </summary>
    public void Register(RegisterNode cmd, string nodeId, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (string.IsNullOrWhiteSpace(cmd.TenantId) || !NodeIds.NameShape.IsMatch(cmd.Name ?? string.Empty)) return;
        if (!CommandTime.IsSha256Hex(cmd.KeyHash) || _keysHeld.Contains(cmd.KeyHash)) return;
        if (Exists && !string.Equals(_id, nodeId, StringComparison.Ordinal)) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!Exists)
            RaiseEvent(new NodeRegisteredV1(cmd.TenantId, cmd.Name!, cmd.KeyHash, now, cmd.Metadata));
        else
            RaiseEvent(new NodeKeyReplacedV1(cmd.KeyHash, now, cmd.Metadata));
    }

    /// <summary>Ends the node's key. A node that holds none: nothing.</summary>
    public void RevokeKey(RevokeNodeKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _keyHash is null) return;
        RaiseEvent(new NodeKeyRevokedV1(CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>
    /// A report of the node's own: brings it up when it was not, and records the readings when what placement reads changed or
    /// <paramref name="recordEvery"/> has passed since the last recorded. True when the node is registered and holds a key, so the
    /// caller counts the report as the node heard; false (nothing recorded) otherwise.
    /// </summary>
    public bool Report(ReportReadings cmd, TimeSpan recordEvery, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _keyHash is null) return false;
        var devices = cmd.Devices ?? [];
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        var cameUp = _state != Up;
        if (cameUp) RaiseEvent(new NodeStateChangedV1(Up, now, cmd.Metadata));
        if (cameUp || Placement.Capability(cmd.Driver, devices) != _capability || now - _readingsAt >= recordEvery)
            RaiseEvent(new NodeReadingsReportedV1(cmd.Driver, devices.ToJsonString(), now, cmd.Metadata));
        return true;
    }

    /// <summary>Whether the node holds a key now: a fact a node without one tells is not heard.</summary>
    public bool HoldsKey => Exists && _keyHash is not null;

    /// <summary>The clock found the node silent past the bound. Only a node that is up.</summary>
    public void MarkLost(DateTime now)
    {
        if (!Exists || _state != Up) return;
        RaiseEvent(new NodeStateChangedV1(Lost, now, new Dictionary<string, string> { ["$correlationId"] = _id, ["tenant-id"] = _tenantId, ["source"] = "market" }));
    }
}
