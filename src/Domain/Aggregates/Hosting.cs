using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// A node: registered on an account with its key's hash, re-keyed when its name is registered again, its key revoked; up and
/// lost as the market's process manager finds it heard or silent past the bound (it reads the node's readings, which are
/// telemetry and never an event here), and idle once for each stretch it finds it open and up with nothing to run for longer
/// than the platform allows, until an order is placed on it. A node may be onboarded instead: its onboarding starts with a
/// one-time token's hash, its machine claims it with the hash of a key it made itself; an account's node opens at once, and an administrator opens one of the fleet's to the
/// market, closes it and retires it. Stream key = <see cref="NodeIds.Of"/> (the account and the name). Every guard is a silent
/// no-op.
/// </summary>
public class Hosting : AggregateBase
{
    public const string Up = "up";
    public const string Lost = "lost";
    public const string Onboarding = "onboarding";
    public const string Onboarded = "onboarded";
    public const string Open = "open";
    public const string Closed = "closed";
    public const string Retired = "retired";

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string? _keyHash;
    private readonly HashSet<string> _keysHeld = new(StringComparer.Ordinal);
    private string _state = string.Empty;
    /// <summary>Where the node is on the market: null for a node registered on an account, placed on while it holds a key.</summary>
    private string? _status;
    private string? _tokenHash;
    /// <summary>Every onboarding token the node was given: a redelivered onboard-node never brings back a token replaced.</summary>
    private readonly HashSet<string> _tokensHeld = new(StringComparer.Ordinal);
    private DateTime _tokenExpiresAt;
    /// <summary>A node onboarded, on the fleet or an account: its key is only ever the one its machine made at onboarding, never a registration's.</summary>
    private bool _onboarded;
    /// <summary>What the node's account has set, by the setting's name: the same value again records nothing.</summary>
    private readonly Dictionary<string, long> _settings = new(StringComparer.Ordinal);
    /// <summary>When each setting last changed, by the edge's stamp: a command older than that is a redelivery of one replaced since.</summary>
    private readonly Dictionary<string, DateTime> _settingsAt = new(StringComparer.Ordinal);
    /// <summary>An idle stretch told and not ended: it ends when an order is placed on the node, and with no event when the node is closed, retired or lost.</summary>
    private bool _idle;
    /// <summary>Since when the last stretch told was idle: a command naming that moment or an earlier one is a redelivery, or one a later stretch replaced.</summary>
    private DateTime _idleToldSince;
    private bool Exists => _id.Length > 0;

    public Hosting()
    {
        RegisterTransition<NodeRegisteredV1>(Apply);
        RegisterTransition<NodeKeyReplacedV1>(Apply);
        RegisterTransition<NodeKeyRevokedV1>(Apply);
        RegisterTransition<NodeReadingsReportedV1>(_ => { });
        RegisterTransition<NodeStateChangedV1>(Apply);
        RegisterTransition<NodeOnboardingStartedV1>(Apply);
        RegisterTransition<NodeOnboardedV1>(Apply);
        RegisterTransition<NodeOpenedV1>(_ => _status = Open);
        RegisterTransition<NodeClosedV1>(_ =>
        {
            _status = Closed;
            _idle = false;
        });
        RegisterTransition<NodeIdledV1>(evt =>
        {
            _idle = true;
            _idleToldSince = evt.Since;
        });
        RegisterTransition<NodeIdleEndedV1>(_ => _idle = false);
        RegisterTransition<NodeSettingSetV1>(Apply);
        RegisterTransition<NodeRetiredV1>(_ =>
        {
            _status = Retired;
            _keyHash = null;
            _idle = false;
        });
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

    private void Apply(NodeStateChangedV1 evt)
    {
        _state = evt.State;
        if (_state != Up) _idle = false;
    }

    private void Apply(NodeSettingSetV1 evt)
    {
        if (evt.Value is { } value) _settings[evt.Name] = value;
        else _settings.Remove(evt.Name);
        _settingsAt[evt.Name] = evt.SetAt;
    }

    private void Apply(NodeOnboardingStartedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _onboarded = true;
        _status = Onboarding;
        _tokenHash = evt.TokenHash;
        _tokensHeld.Add(evt.TokenHash);
        _tokenExpiresAt = evt.ExpiresAt;
    }

    private void Apply(NodeOnboardedV1 evt)
    {
        _status = Onboarded;
        _tokenHash = null;
        _keyHash = evt.KeyHash;
        _keysHeld.Add(evt.KeyHash);
    }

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
        if (_onboarded || _status == Retired) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!Exists)
            RaiseEvent(new NodeRegisteredV1(cmd.TenantId, cmd.Name!, cmd.KeyHash, now, cmd.Metadata));
        else
            RaiseEvent(new NodeKeyReplacedV1(cmd.KeyHash, now, cmd.Metadata));
    }

    /// <summary>
    /// Starts onboarding a node, or replaces the token of one still onboarding: the token it held stops working. A
    /// token expired when the command applies, the token the node holds already, or a node past onboarding: nothing.
    /// </summary>
    public void StartOnboarding(OnboardNode cmd, string nodeId, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (string.IsNullOrWhiteSpace(cmd.TenantId) || !NodeIds.NameShape.IsMatch(cmd.Name ?? string.Empty)) return;
        if (!CommandTime.IsSha256Hex(cmd.TokenHash)) return;
        if (Exists && (!string.Equals(_id, nodeId, StringComparison.Ordinal) || _status != Onboarding || _tokensHeld.Contains(cmd.TokenHash))) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        var expiresAt = cmd.ExpiresAt.ToUniversalTime();
        if (expiresAt <= now) return;
        RaiseEvent(new NodeOnboardingStartedV1(cmd.TenantId, cmd.Name!, cmd.TokenHash, expiresAt, now, cmd.Metadata));
    }

    /// <summary>
    /// The machine claims its onboarding with the token of the node's onboarding, before it expired, and the hash of the key it made:
    /// the node is onboarded and that key opens it, and it opens to orders at once when the edge says so (an account's node: its own people bring it on). Another token, one past its expiry, a node not onboarding, or a key hash the node
    /// ever held: nothing.
    /// </summary>
    public void ClaimOnboarding(ClaimOnboarding cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _status != Onboarding || !string.Equals(cmd.TokenHash, _tokenHash, StringComparison.Ordinal)) return;
        if (!CommandTime.IsSha256Hex(cmd.KeyHash) || _keysHeld.Contains(cmd.KeyHash)) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (now > _tokenExpiresAt) return;
        RaiseEvent(new NodeOnboardedV1(cmd.KeyHash, now, cmd.Metadata));
        if (cmd.Opens) RaiseEvent(new NodeOpenedV1(now, cmd.Metadata));
    }

    /// <summary>Opens an onboarded or closed node that holds a key to the market. Any other: nothing.</summary>
    public void OpenToMarket(OpenNode cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _status is not (Onboarded or Closed) || _keyHash is null) return;
        RaiseEvent(new NodeOpenedV1(CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>Closes an open node, or one registered on an account, to the market: no order is placed on it after. Any other: nothing.</summary>
    public void CloseToMarket(CloseNode cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _status is not (Open or null)) return;
        RaiseEvent(new NodeClosedV1(CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>Retires the node: its key opens nothing, and nothing brings it back. A node retired already: nothing.</summary>
    public void Retire(RetireNode cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _status == Retired) return;
        RaiseEvent(new NodeRetiredV1(CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

    /// <summary>
    /// Records a setting of the node as its account gave it, or puts it back to the machine's own. The value it holds already, a name or a
    /// value no setting takes, a node that does not exist or is retired: nothing. The edge holds the list of settings and each one's bounds.
    /// </summary>
    public void SetSetting(SetNodeSetting cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _status == Retired || !NodeIds.SettingShape.IsMatch(cmd.Name ?? string.Empty) || cmd.Value < 0) return;
        var held = _settings.TryGetValue(cmd.Name!, out var value) ? value : (long?)null;
        if (held == cmd.Value) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (_settingsAt.TryGetValue(cmd.Name!, out var latest) && now < latest) return;
        RaiseEvent(new NodeSettingSetV1(cmd.Name!, cmd.Value, now, cmd.Metadata));
    }

    /// <summary>Ends the node's key. A node that holds none: nothing.</summary>
    public void RevokeKey(RevokeNodeKey cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _keyHash is null) return;
        RaiseEvent(new NodeKeyRevokedV1(CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }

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

    /// <summary>
    /// The process manager found the node open with nothing to run for longer than the platform allows: it is idle, told once for
    /// each stretch. Only a node that holds a key, is up and takes orders (open, or registered on an account). One idle already, a stretch said to start
    /// after the command applies or at no time at all, or one no later than the last stretch told (a redelivery after that stretch ended): nothing.
    /// </summary>
    public void MarkIdle(MarkNodeIdle cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || _keyHash is null || _state != Up || _status is not (Open or null) || _idle) return;
        if (cmd.Since == default) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        var since = cmd.Since.ToUniversalTime();
        if (since > now || since <= _idleToldSince) return;
        RaiseEvent(new NodeIdledV1(since, now, cmd.Metadata));
    }

    /// <summary>The process manager placed an order on a node said idle: its idle stretch ended. A node that is not idle now: nothing.</summary>
    public void MarkActive(MarkNodeActive cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || !_idle) return;
        RaiseEvent(new NodeIdleEndedV1(CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, cmd.Metadata));
    }
}
