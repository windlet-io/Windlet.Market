using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// An order's life: queued → placed on a node's device by the market's clock → pulling → running (as its node tells it) → ended,
/// by the node's own terminal fact or by the market (stopped before it was placed, a stop its node never confirmed, no node in
/// time, its node lost). Stream key = the order's id. Every guard is a silent no-op: the edge refuses in words first, and a
/// redelivery, a late fact or a fact about another node's order is not domain history. Only the id and the command handlers are
/// public; the state is the events' business (the Synchroniser projects it, the clock's view folds it).
/// </summary>
public class Ordering : AggregateBase
{
    public const string Queued = "queued";
    public const string Pulling = "pulling";
    public const string Running = "running";
    public const string Ended = "ended";

    /// <summary>The facts a node tells about an order, best-peer's types.</summary>
    public static readonly IReadOnlySet<string> FactTypes = new HashSet<string>(StringComparer.Ordinal)
        { "ImagePulling", "ImagePulled", "JobStarted", "JobFinished", "JobFailed", "JobStopped" };

    public const int ImageMaxLength = 512;
    private const int ReasonMaxLength = 500;

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string _tenantId = string.Empty;
    private string _phase = string.Empty;
    private string? _nodeId;
    private bool _stopping;
    private readonly HashSet<string> _factIds = new(StringComparer.Ordinal);
    private bool Exists => _id.Length > 0;
    private bool IsLive => Exists && _phase != Ended;
    private bool Placed => _nodeId is not null;

    public Ordering()
    {
        RegisterTransition<JobQueuedV1>(Apply);
        RegisterTransition<JobPlacedV1>(Apply);
        RegisterTransition<JobStoppingV1>(Apply);
        RegisterTransition<NodeFactReportedV1>(Apply);
        RegisterTransition<JobFailedV1>(Apply);
        RegisterTransition<JobStoppedV1>(Apply);
    }

    public static Ordering Create() => new();

    private void Apply(JobQueuedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
    }

    private void Apply(JobPlacedV1 evt) => _nodeId = evt.NodeId;

    private void Apply(JobStoppingV1 evt) => _stopping = true;

    private void Apply(NodeFactReportedV1 evt)
    {
        _factIds.Add(evt.FactId);
        _phase = PhaseAfter(_phase, evt.FactType);
    }

    private void Apply(JobFailedV1 evt) => _phase = Ended;

    private void Apply(JobStoppedV1 evt) => _phase = Ended;

    /// <summary>The phase a node's fact moves an order to: pulling from queued, running once started, ended by a terminal fact.</summary>
    public static string PhaseAfter(string phase, string factType) => factType switch
    {
        "ImagePulling" when phase == Queued => Pulling,
        "JobStarted" => Running,
        "JobFinished" or "JobFailed" or "JobStopped" => Ended,
        _ => phase
    };

    /// <summary>Takes the order. A redelivery (the id is an order's already) adds nothing; so does a payload no schema would have passed.</summary>
    public void Queue(RunJob cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (Exists) return;
        if (!Guid.TryParse(cmd.CorrelationId, out var id) || id == Guid.Empty) return;
        if (string.IsNullOrWhiteSpace(cmd.TenantId) || !NodeIds.NameShape.IsMatch(cmd.Size ?? string.Empty)) return;
        var image = InputText.Sanitise(cmd.Image, ImageMaxLength);
        if (image is null || string.IsNullOrWhiteSpace(cmd.ComputeApi) || string.IsNullOrWhiteSpace(cmd.Currency)) return;
        if (cmd.MemoryBytes < 0 || cmd.PricePerSecond < 0 || cmd.DeadlineSeconds is <= 0) return;

        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new JobQueuedV1(cmd.TenantId, cmd.Size!, image, cmd.Args ?? [], cmd.DeadlineSeconds, cmd.MemoryBytes, cmd.ComputeApi,
            cmd.ComputeVersion, cmd.PricePerSecond, cmd.Currency, cmd.SenderId, cmd.SenderKind, now, cmd.Metadata));
    }

    /// <summary>The clock places the order on a node's device. Only a live order not placed yet.</summary>
    public void Place(string nodeId, string node, string nodeTenantId, string device, DateTime now)
    {
        if (!IsLive || Placed) return;
        RaiseEvent(new JobPlacedV1(nodeId, node, nodeTenantId, device, now, Metadata()));
    }

    /// <summary>
    /// The ordering account stops its order: not placed yet, it ends here and now; placed, its node is asked to stop it and the
    /// node's JobStopped ends it. Another account's order, an ended one, or one asked already: nothing. The ask is timed when
    /// the market takes it, not when the edge sent it: the clock's grace runs from it, and a stop that waited in the queue
    /// still leaves the node its whole grace.
    /// </summary>
    public void StopByClient(StopJob cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!IsLive || !string.Equals(_tenantId, cmd.TenantId, StringComparison.Ordinal)) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!Placed)
            RaiseEvent(new JobStoppedV1("stopped by its client", now, cmd.Metadata));
        else if (!_stopping)
            RaiseEvent(new JobStoppingV1("stopped by its client", now > utcNow ? now : utcNow, cmd.Metadata));
    }

    /// <summary>The clock asks the node to stop a placed order (past its deadline). Once.</summary>
    public void AskToStop(string reason, DateTime now)
    {
        if (!IsLive || !Placed || _stopping) return;
        RaiseEvent(new JobStoppingV1(Bounded(reason), now, Metadata()));
    }

    /// <summary>The market ends a live order as failed.</summary>
    public void Fail(string reason, DateTime now)
    {
        if (!IsLive) return;
        RaiseEvent(new JobFailedV1(Bounded(reason), now, Metadata()));
    }

    /// <summary>The market ends a live order as stopped.</summary>
    public void Stop(string reason, DateTime now)
    {
        if (!IsLive) return;
        RaiseEvent(new JobStoppedV1(Bounded(reason), now, Metadata()));
    }

    /// <summary>
    /// A fact the node told about this order, recorded verbatim. Only from the node the order is placed on, of a type a node tells,
    /// while the order is live, and once per fact id: a node redelivers what it could not be sure arrived, and the market may
    /// have ended the order before the node's word came.
    /// </summary>
    public void RecordFact(string nodeId, string factId, string factType, string fact, IDictionary<string, string> metadata, DateTime utcNow)
    {
        Ensure.NotNull(metadata, nameof(metadata));
        if (!IsLive || !string.Equals(_nodeId, nodeId, StringComparison.Ordinal)) return;
        if (string.IsNullOrWhiteSpace(factId) || !FactTypes.Contains(factType) || _factIds.Contains(factId)) return;
        var now = CommandTime.AppliesOf(metadata) ?? utcNow;
        RaiseEvent(new NodeFactReportedV1(nodeId, factId, factType, fact, now, new Dictionary<string, string>(metadata) { ["$correlationId"] = _id, ["tenant-id"] = _tenantId }));
    }

    /// <summary>The metadata of a fact the market itself decides: the order's stream and its account.</summary>
    private Dictionary<string, string> Metadata() => new() { ["$correlationId"] = _id, ["tenant-id"] = _tenantId, ["source"] = "market" };

    private static string Bounded(string reason) => InputText.Sanitise(reason, ReasonMaxLength) ?? "ended by the market";
}
