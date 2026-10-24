using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// A node: registered on an account with its key's hash, re-keyed when its name is registered again, its key revoked; up and
/// lost as the market's process manager finds it heard or silent past the bound (it reads the node's readings, which are
/// telemetry and never an event here). Stream key = <see cref="NodeIds.Of"/> (the account and the name). Every guard is a silent
/// no-op.
/// </summary>
public class Hosting : AggregateBase
{
    public const string Up = "up";
    public const string Lost = "lost";

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string? _keyHash;
    private readonly HashSet<string> _keysHeld = new(StringComparer.Ordinal);
    private string _state = string.Empty;
    private bool Exists => _id.Length > 0;

    public Hosting()
    {
        RegisterTransition<NodeRegisteredV1>(Apply);
        RegisterTransition<NodeKeyReplacedV1>(Apply);
        RegisterTransition<NodeKeyRevokedV1>(Apply);
        RegisterTransition<NodeReadingsReportedV1>(_ => { });
        RegisterTransition<NodeStateChangedV1>(Apply);
    }

    public static Hosting Create() => new();

    private void Apply(NodeRegisteredV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _keyHash = evt.KeyHash;
        _keysHeld.Add(evt.KeyHash);
    }

    private void Apply(NodeKeyReplacedV1 evt)
    {
        _keyHash = evt.KeyHash;
        _keysHeld.Add(evt.KeyHash);
    }

    private void Apply(NodeKeyRevokedV1 evt) => _keyHash = null;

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

    /// <summary>Registered and holding a key: what the node reports is its word.</summary>
    public bool HoldsKey => Exists && _keyHash is not null;

    /// <summary>The process manager heard the node: it is up. Only a node that holds a key and is not up already.</summary>
    public void MarkUp(MarkNodeUp cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _keyHash is null || _state == Up) return;
        RaiseEvent(new NodeStateChangedV1(Up, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>The process manager found the node silent past the bound: it is lost. Only a node that is up.</summary>
    public void MarkLost(MarkNodeLost cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _state != Up) return;
        RaiseEvent(new NodeStateChangedV1(Lost, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }
}
