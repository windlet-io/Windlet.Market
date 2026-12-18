using Domain.Commands;
using Domain.Events;
using Domain.Services;
using Evento;

namespace Domain.Aggregates;

/// <summary>
/// An order's life: queued → placed on a node's device → pulling → running (as its node tells it) → ended, by the node's own
/// terminal fact or by the market (stopped before it was placed, a stop its node never confirmed, no node in time, its node
/// lost). An order its node fails before its job starts, for a reason on the node's side (<see cref="NodeSideReasons"/>, or
/// the market's own: the node lost, its inputs not fetched), is queued again as its next attempt and never placed on that node
/// again, up to <see cref="MaxAttempts"/>; past that it ends, saying nothing was billed and to order it again later. What is due on a clock (a placement, a deadline, a grace) is a command of the market's process manager. Stream key =
/// the order's id. Every guard is a silent no-op: the edge refuses in words first, and a redelivery, a late fact or a fact about
/// another node's order is not domain history. Only the id and the command handlers are public; the state is the events'
/// business (the Synchroniser projects it).
/// </summary>
public class Ordering : AggregateBase
{
    public const string Queued = "queued";
    public const string Pulling = "pulling";
    public const string Running = "running";
    public const string Ended = "ended";

    /// <summary>The facts a node tells about an order, windlet-node's types.</summary>
    public static readonly IReadOnlySet<string> FactTypes = new HashSet<string>(StringComparer.Ordinal)
        { "ImagePulling", "ImagePulled", "InputsFetched", "JobStarted", "JobListening", "JobFinished", "JobFailed", "JobStopped" };

    /// <summary>Why the market fails an order: fail-job's Why.</summary>
    public static class Why
    {
        public const string NodeLost = "node-lost";
        public const string NoNodeInTime = "no-node-in-time";
        public const string InputsNotFetched = "inputs-not-fetched";
    }

    /// <summary>The reasons the market's own decisions record.</summary>
    public const string NodeLostReason = "the node that ran it was lost";
    public const string NoNodeInTimeReason = "no node could take it within the platform's queue wait";
    public const string InputsNotFetchedReason = "its inputs were not fetched within storage.input_seconds";
    public const string PastDeadlineReason = "past its deadline_seconds";
    /// <summary>What a node's reason starts with when it says which input failed and what to do: the reason is the node's side as the plain one is.</summary>
    public const string InputNotFetchedPrefix = "its inputs were not fetched: ";

    /// <summary>The most a fetch's reason may be and queue its order again: what its last attempt adds to it still fits the reason's bound.</summary>
    private const int InputNotFetchedMaxLength = 400;
    public const string NoOtherNodeReason = "no other node could take it after its node failed it, so nothing was billed: order it again later";
    /// <summary>What a smaller image can change and waiting cannot: the words for an order whose node had no room for its image.</summary>
    private const string SmallerImage = "get-menu's image_most_bytes says the largest image the nodes pull now, so order one that fits rather than this one again";
    public const string NoRoomForImageReason = "its image did not fit on the last node that tried it and no other could take it, so nothing was billed: " + SmallerImage;
    private static readonly IReadOnlySet<string> ImageTooLargeReasons = new HashSet<string>(StringComparer.Ordinal) { "the node has no room for its image", "its image is larger than the node allows" };

    /// <summary>The attempts an order has: the first placement and two more after a node fails it.</summary>
    public const int MaxAttempts = 3;

    /// <summary>
    /// The reasons a node fails an order for that are its own and not the order's (Windlet.Node's): another node may run it. An
    /// image not found, a container that failed or ran out of memory, a registry on a private address are the order's.
    /// </summary>
    public static readonly IReadOnlySet<string> NodeSideReasons = new HashSet<string>(StringComparer.Ordinal)
    {
        "the node could not record its run in WINDLET_DATA, so it stopped it rather than leave it to outlive the node",
        "its device is still held by an order that did not stop",
        "the host memory this node's jobs share is held by the orders it runs: its size's host memory is not free here",
        "its size's host memory is more than this node's jobs share",
        "the node that ran it was restarted",
        "the node that ran it was stopped by its owner",
        "the container engine failed: the node's owner reads why in its log",
        "the device is not available to this engine",
        "the device it was placed on already runs another order on this node: a device runs one order at a time",
        "the node has no room for its image",
        "its image is larger than the node allows",
        "its image's pull made no progress within the node's bound, so the node gave it up",
        "its image was not pulled within the longest pull the node allows",
        "its image's registry is not one its owner lets this node pull from",
        "its inputs were not fetched",
        "its inputs need more disk than the node has free",
        "the node could not make the order's disk",
        "the node has no room for the order's disk",
        "this node does not offer the network its placement named",
        "the node could not open the order's network",
        "this node does not land an order's results as its placement asked"
    };
    /// <summary>The network an order may ask for: the sites the platform lists. An order that asks for none has no network at all.</summary>
    public const string NetworkSites = "sites";
    /// <summary>The ports an order may ask to answer on: the job runs as an unprivileged user, which binds none below these.</summary>
    public const int LowestPort = 1024;
    public const int HighestPort = 65535;
    public const int EndpointMaxLength = 256;
    public const string UnconfirmedSuffix = "; the node did not confirm in time";

    public const string OutputPending = "pending";
    public const string OutputStored = "stored";
    public const string OutputFailed = "failed";
    public const string OutputForgotten = "forgotten";

    public const int ImageMaxLength = 512;
    /// <summary>The longest name an order takes (Windlet.Ui#281).</summary>
    public const int NameMaxLength = 80;
    public const int ListedFilesPerEvent = 100;
    public const int MaxFiles = 1000;
    public static readonly IReadOnlySet<string> OutputFailureReasons = new HashSet<string>(StringComparer.Ordinal)
        { "its output was larger than its disk", "its output was not uploaded within storage.output_seconds", "the store refused its output" };
    private const int ReasonMaxLength = 500;

    private string _id = string.Empty;
    public override string AggregateId => _id;

    private string _tenantId = string.Empty;
    private string? _heldTo;

    /// <summary>Placed on a node of its own account's: it costs nothing however it was ordered (Windlet.Ui#173).</summary>
    private bool _onOwnNode;
    private string _phase = string.Empty;
    private string? _nodeId;
    /// <summary>Why the node was asked to stop the order; null until it is.</summary>
    private string? _stopping;
    /// <summary>When it was asked: a stop its node never confirms is billed up to here, never through the grace.</summary>
    private DateTime? _stopAskedAt;
    private long? _diskBytes;
    private int? _port;
    private bool _listening;
    private bool _lands;
    private readonly HashSet<string> _landed = new(StringComparer.Ordinal);
    private bool _started;
    /// <summary>When the node's JobStarted was recorded, on the platform's clock: what an order's metering counts from.</summary>
    private DateTime? _startedAt;
    private decimal _pricePerSecond;
    private string _currency = string.Empty;
    private bool _imageTooLarge;
    private int _attempt = 1;
    /// <summary>The offers an order by an offer or a filter accepts (Windlet.Ui#141), each at its queued price; null for an order by size.</summary>
    private IList<AcceptedOffer>? _accepted;
    private readonly HashSet<string> _tried = new(StringComparer.Ordinal);
    private string? _output;
    private (int? Days, DateTime? Until) _keep;
    /// <summary>The names people gave files of the stored output (Windlet.Ui#252), by path; a file not here has its made name.</summary>
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private long _resultsBytes;
    /// <summary>When results were last set or cleared, by the edge's stamp: a command no later than that is a redelivery, or one replaced since.</summary>
    private DateTime? _resultsAt;
    public const long ResultsMaxBytes = 256 * 1024;
    public const int OutputNameMaxLength = 80;
    public const int OutputPathMaxLength = 1024;
    /// <summary>The most days an output's own value keeps it, counted from when it is stored, as storage.keep_days allows.</summary>
    public const int KeepDaysMost = 3650;
    private const int ExpiredReasonMaxLength = 300;
    private readonly HashSet<string> _factIds = new(StringComparer.Ordinal);
    private bool Exists => _id.Length > 0;
    private bool IsLive => Exists && _phase != Ended;
    private bool Placed => _nodeId is not null;

    public Ordering()
    {
        RegisterTransition<JobQueuedV1>(Apply);
        RegisterTransition<JobQueuedV2>(Apply);
        RegisterTransition<JobQueuedV3>(Apply);
        RegisterTransition<JobQueuedV4>(Apply);
        RegisterTransition<JobQueuedV6>(Apply);
        RegisterTransition<JobQueuedV7>(Apply);
        RegisterTransition<JobQueuedV8>(Apply);
        RegisterTransition<JobQueuedV9>(Apply);
        RegisterTransition<JobQueuedV10>(Apply);
        RegisterTransition<JobQueuedV11>(Apply);
        RegisterTransition<InputsResolvedV1>(_ => { });
        RegisterTransition<InputsResolvedV2>(_ => { });
        RegisterTransition<JobPlacedV1>(Apply);
        RegisterTransition<JobPlacedV2>(Apply);
        RegisterTransition<JobPlacedV3>(Apply);
        RegisterTransition<OutputsStoredV1>(_ => _output = OutputStored);
        RegisterTransition<OutputListedV1>(_ => { });
        RegisterTransition<OutputsStoredV2>(_ => _output = OutputStored);
        RegisterTransition<OutputsStoredV3>(_ => _output = OutputStored);
        RegisterTransition<OutputListedV2>(_ => { });
        RegisterTransition<OutputFailedV1>(_ => _output = OutputFailed);
        RegisterTransition<OutputForgottenV1>(_ => _output = OutputForgotten);
        RegisterTransition<OutputKeepSetV1>(evt => _keep = (evt.Days, evt.Until));
        RegisterTransition<OrderNamedV1>(_ => { });
        RegisterTransition<JobHeldToNodeV1>(e => _heldTo = e.Node);
        RegisterTransition<OutputFileNamedV1>(Apply);
        RegisterTransition<OrderResultsSetV1>(evt => (_resultsBytes, _resultsAt) = (evt.Bytes, evt.SetAt));
        RegisterTransition<OutputExpiredV1>(_ => _output = OutputForgotten);
        RegisterTransition<JobStoppingV1>(Apply);
        RegisterTransition<NodeFactReportedV1>(Apply);
        RegisterTransition<JobListeningV1>(Apply);
        RegisterTransition<ResultLandedV1>(evt => _landed.Add(evt.Name));
        RegisterTransition<ResultLandedV2>(evt => _landed.Add(evt.Name));
        RegisterTransition<JobFailedV1>(Apply);
        RegisterTransition<JobRequeuedV1>(Apply);
        RegisterTransition<JobStoppedV1>(Apply);
        RegisterTransition<RunMeteredV1>(_ => { });
    }

    public static Ordering Create() => new();

    private void Apply(JobQueuedV1 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.PricePerSecond;
        _currency = evt.Currency;
    }

    private void Apply(JobQueuedV2 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.PricePerSecond;
        _currency = evt.Currency;
    }

    private void Apply(JobQueuedV3 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.PricePerSecond;
        _currency = evt.Currency;
        _diskBytes = evt.DiskBytes;
    }

    private void Apply(JobQueuedV6 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.PricePerSecond;
        _currency = evt.Currency;
        _diskBytes = evt.DiskBytes;
    }

    private void Apply(JobQueuedV7 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.PricePerSecond;
        _currency = evt.Currency;
        _diskBytes = evt.DiskBytes;
        _port = evt.Port;
    }

    private void Apply(JobQueuedV8 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.PricePerSecond;
        _currency = evt.Currency;
        _diskBytes = evt.DiskBytes;
        _port = evt.Port;
        _lands = evt.Land;
    }

    private void Apply(JobQueuedV10 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.PricePerSecond;
        _currency = evt.Currency;
        _diskBytes = evt.DiskBytes;
        _port = evt.Port;
        _lands = evt.Land;
    }

    /// <summary>As the ninth: an order by an offer or a filter, billed at its highest accepted price until its placement sets one.</summary>
    private void Apply(JobQueuedV11 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.Accepted.Max(a => a.PricePerSecond);
        _accepted = evt.Accepted;
        _currency = evt.Currency;
        _diskBytes = evt.DiskBytes;
        _port = evt.Port;
        _lands = evt.Land;
    }

    /// <summary>An order by an offer or a filter is billed at its highest accepted price until its placement sets one (Windlet.Ui#142), the price of the offer its card sells as.</summary>
    private void Apply(JobQueuedV9 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.Accepted.Max(a => a.PricePerSecond);
        _accepted = evt.Accepted;
        _currency = evt.Currency;
        _diskBytes = evt.DiskBytes;
        _port = evt.Port;
        _lands = evt.Land;
    }

    private void Apply(JobQueuedV4 evt)
    {
        _id = evt.Metadata["$correlationId"];
        _tenantId = evt.TenantId;
        _phase = Queued;
        _pricePerSecond = evt.PricePerSecond;
        _currency = evt.Currency;
        _diskBytes = evt.DiskBytes;
    }

    private void Apply(JobPlacedV1 evt) => PlacedOn(evt.NodeId, evt.NodeTenantId);

    private void Apply(JobPlacedV2 evt) => PlacedOn(evt.NodeId, evt.NodeTenantId);

    private void PlacedOn(string nodeId, string nodeTenantId)
    {
        _nodeId = nodeId;
        _onOwnNode = string.Equals(nodeTenantId, _tenantId, StringComparison.Ordinal);
    }

    private void Apply(JobPlacedV3 evt)
    {
        PlacedOn(evt.NodeId, evt.NodeTenantId);
        _pricePerSecond = evt.PricePerSecond;
    }

    private void Apply(JobStoppingV1 evt)
    {
        _stopping = evt.Reason;
        _stopAskedAt = evt.AskedAt;
    }

    private void Apply(NodeFactReportedV1 evt)
    {
        _factIds.Add(evt.FactId);
        if (evt.FactType == "JobStarted")
        {
            _started = true;
            _startedAt ??= evt.ReportedAt;
        }
        if ((evt.FactType is "JobFinished" or "JobStopped" || OutputFollows(evt)) && _started && _diskBytes is not null) _output = OutputPending;
        _phase = PhaseAfter(_phase, evt.FactType);
    }

    private void Apply(JobListeningV1 evt)
    {
        _factIds.Add(evt.FactId);
        _listening = true;
    }

    private void Apply(JobFailedV1 evt) => _phase = Ended;

    private void Apply(JobRequeuedV1 evt)
    {
        _tried.Add(evt.NodeId);
        if (evt.FactId is { } factId) _factIds.Add(factId);
        _nodeId = null;
        _onOwnNode = false;
        // Off its card, an order by an offer or a filter is priced at the highest offer it accepts again until it is placed (Windlet.Ui#142).
        if (_accepted is { Count: > 0 } accepted) _pricePerSecond = accepted.Max(a => a.PricePerSecond);
        _phase = Queued;
        _attempt = evt.Attempt;
        _imageTooLarge = ImageTooLargeReasons.Contains(evt.Reason);
    }

    private void Apply(JobStoppedV1 evt)
    {
        if (_started && _diskBytes is not null) _output = OutputPending;
        _phase = Ended;
    }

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
        if (string.IsNullOrWhiteSpace(cmd.TenantId)) return;
        // An order names what it accepts (Windlet.Ui#141, its account's own card since Windlet.Ui#171): the offer it asked for and each offer with its
        // device names. An order by size, and a node's floors (Windlet.Ui#167), are retired (Windlet.Ui#234); their events stay readable.
        if (!NodeIds.NameShape.IsMatch(cmd.Asked ?? string.Empty)) return;
        if (cmd.Accepted is not { Count: > 0 } accepted || accepted.Any(a => a is null || !NodeIds.NameShape.IsMatch(a.Offer ?? string.Empty) || a.PricePerSecond < 0
                || string.IsNullOrWhiteSpace(a.Model) || a.DeviceNames is not { Count: > 0 } names || names.Any(string.IsNullOrWhiteSpace))
            || accepted.Select(a => a.Offer).Distinct(StringComparer.Ordinal).Count() != accepted.Count) return;
        var image = InputText.Sanitise(cmd.Image, ImageMaxLength);
        if (image is null || string.IsNullOrWhiteSpace(cmd.ComputeApi) || string.IsNullOrWhiteSpace(cmd.Currency)) return;
        if (cmd.MemoryBytes < 0 || cmd.HostMemoryBytes < 0 || cmd.DeadlineSeconds is <= 0 || cmd.ImageBytes <= 0) return;
        if (cmd.Network is not (null or NetworkSites)) return;
        if (cmd.Network is NetworkSites && (cmd.DiskBytes is null || cmd.Sites is not { Count: > 0 })) return;
        if (cmd.Land == true && cmd.DiskBytes is null) return;
        if (cmd.ResolvedInputs is { } named && named.Any(i => i is { Store: { } store } && !OwnStore(store))) return;
        if (cmd.Port is { } asked && (asked is < LowestPort or > HighestPort || cmd.DiskBytes is null || string.IsNullOrWhiteSpace(cmd.Endpoint) || cmd.Endpoint.Length > EndpointMaxLength)) return;
        if ((cmd.Node is null) != (cmd.Store is null)) return;
        if (cmd.Node is { } held && (!NodeIds.NameShape.IsMatch(held) || LocalStoreNode(cmd.Store!) != held)) return;
        if (cmd.ResolvedInputs is { } local && local.Any(i => i is { Store: { } store } && LocalStoreNode(store) is { } node && node != cmd.Node)) return;

        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        // Who placed it: the command's sender, which the Worker lifted into its metadata (Windlet.Ui#48); the order keeps it as it did.
        var senderId = cmd.Metadata.TryGetValue("sender-id", out var sid) ? sid : null;
        var senderKind = cmd.Metadata.TryGetValue("sender-kind", out var skind) ? skind : null;
        RaiseEvent(new JobQueuedV9(cmd.TenantId, cmd.Asked!, [.. accepted.Select(a => new AcceptedOffer(a.Offer, a.PricePerSecond, a.Model.Trim(), [.. a.DeviceNames!.Select(n => n.Trim())]))], image, cmd.Args ?? [],
            cmd.DeadlineSeconds, cmd.MemoryBytes, cmd.ComputeApi, cmd.ComputeVersion, cmd.HostMemoryBytes, cmd.DiskBytes, cmd.ImageBytes, cmd.Inputs ?? [],
            cmd.Network, cmd.Network is null ? null : cmd.Sites, cmd.Port, cmd.Endpoint, cmd.Land == true, cmd.Currency, senderId, senderKind, now, cmd.Metadata));
        if (cmd.DiskBytes is not null && cmd.ResolvedInputs is { Count: > 0 } resolved)
        {
            if (resolved.Any(r => r.Store is not null))
                RaiseEvent(new InputsResolvedV2(resolved.Select(r => new ResolvedInputV2(r.Key, r.Bytes, r.Store)).ToList(), now, cmd.Metadata));
            else
                RaiseEvent(new InputsResolvedV1(resolved.Select(r => new ResolvedInput(r.Key, r.Bytes)).ToList(), now, cmd.Metadata));
        }
        if (cmd.DiskBytes is not null && cmd.KeepDays is { } days && days is >= 0 and <= KeepDaysMost)
            RaiseEvent(new OutputKeepSetV1(days, null, now, cmd.Metadata));
        if (InputText.Sanitise(cmd.Name, 2 * NameMaxLength) is { } name && name.EnumerateRunes().Count() <= NameMaxLength)
            RaiseEvent(new OrderNamedV1(name, now, cmd.Metadata));
        if (cmd.Node is { } node)
            RaiseEvent(new JobHeldToNodeV1(node, cmd.Store!, now, cmd.Metadata));
    }

    /// <summary>One file of an order that asked to land its results is stored, on the platform's storage or, with Store, in the account's own (Windlet.Ui#288). Whatever the order's phase, since a file may finish uploading as it ends; the same name twice adds nothing.</summary>
    public void LandResult(LandJobResult cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!_lands || !Ours(cmd.TenantId) || cmd.Bytes < 0 || string.IsNullOrEmpty(cmd.Name) || _landed.Contains(cmd.Name)) return;
        if (cmd.Store is { } store && !OnItsNode(store)) return;
        var landedAt = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (cmd.Store is not null)
            RaiseEvent(new ResultLandedV2(cmd.Name, cmd.Bytes, cmd.Sha256, cmd.Store, landedAt, Metadata(cmd.Metadata)));
        else
            RaiseEvent(new ResultLandedV1(cmd.Name, cmd.Bytes, cmd.Sha256, landedAt, Metadata(cmd.Metadata)));
    }

    /// <summary>
    /// The process manager places the order on a node's device. Only a live order of this account not placed yet, on a node whose
    /// id is the one its account and name make, as one of the offers it accepts, at that offer's queued price (Windlet.Ui#142); an order by size,
    /// taken before Windlet.Ui#234, accepts none and is never placed.
    /// </summary>
    public void Place(PlaceJob cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!IsLive || Placed || !Ours(cmd.TenantId)) return;
        if (string.IsNullOrWhiteSpace(cmd.NodeTenantId) || !NodeIds.NameShape.IsMatch(cmd.Node ?? string.Empty) || string.IsNullOrWhiteSpace(cmd.Device)) return;
        if (!string.Equals(cmd.NodeId, NodeIds.Of(cmd.NodeTenantId, cmd.Node!), StringComparison.Ordinal)) return;
        if (_tried.Contains(cmd.NodeId)) return;
        if (_heldTo is { } heldTo && (!string.Equals(cmd.Node, heldTo, StringComparison.Ordinal) || !Ours(cmd.NodeTenantId))) return;
        var placedAt = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        // An order by size (taken before Windlet.Ui#234) accepts no offer and is placed no more.
        if (_accepted?.FirstOrDefault(a => string.Equals(a.Offer, cmd.Offer, StringComparison.Ordinal)) is not { } sold) return;
        RaiseEvent(new JobPlacedV3(cmd.NodeId, cmd.Node!, cmd.NodeTenantId, cmd.Device, _diskBytes, sold.Offer, sold.Model, sold.PricePerSecond, placedAt, Metadata(cmd.Metadata)));
    }

    /// <summary>
    /// The ordering account stops its order: not placed yet, it ends here and now; placed, its node is asked to stop it and the
    /// node's JobStopped ends it. Another account's order, an ended one, or one asked already: nothing. The ask is timed when
    /// the market takes it, not when the edge sent it: the grace runs from it, and a stop that waited in the queue
    /// still leaves the node its whole grace.
    /// </summary>
    public void StopByClient(StopJob cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!IsLive || !Ours(cmd.TenantId)) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (!Placed)
        {
            RaiseEvent(new JobStoppedV1("stopped by its client", now, cmd.Metadata));
            Meter(RunMeteredV1.Client, now, cmd.Metadata);
        }
        else if (_stopping is null)
            RaiseEvent(new JobStoppingV1("stopped by its client", now > utcNow ? now : utcNow, cmd.Metadata));
    }

    /// <summary>
    /// The process manager asks the node to stop a placed order past its deadline. Once. Timed when the market takes it, as a
    /// client's stop is: the grace runs from it.
    /// </summary>
    public void StopOverdue(StopOverdueJob cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!IsLive || !Placed || _stopping is not null || !Ours(cmd.TenantId)) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new JobStoppingV1(PastDeadlineReason, now > utcNow ? now : utcNow, Metadata(cmd.Metadata)));
    }

    /// <summary>
    /// The process manager ends a live order as failed, for one of the market's reasons: its node lost (a placed order only), or
    /// no node in time (one not placed yet). Any other reason, or one that does not fit the order: nothing. A placed order whose
    /// job has not started is the node's failure: it is queued again while it has attempts left.
    /// </summary>
    public void Fail(FailJob cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!IsLive || !Ours(cmd.TenantId)) return;
        if (Placed && cmd.NodeId is { Length: > 0 } decidedOn && !string.Equals(decidedOn, _nodeId, StringComparison.Ordinal)) return;
        var reason = cmd.Why switch
        {
            Why.NodeLost when Placed => NodeLostReason,
            Why.NoNodeInTime when !Placed => _attempt > 1 ? (_imageTooLarge ? NoRoomForImageReason : NoOtherNodeReason) : NoNodeInTimeReason,
            Why.InputsNotFetched when Placed && !_started => InputsNotFetchedReason,
            _ => null
        };
        if (reason is null) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (Placed && !_started && _stopping is null) FailedOnTheNode(reason, null, now, cmd.Metadata);
        else
        {
            RaiseEvent(new JobFailedV1(reason, now, Metadata(cmd.Metadata)));
            Meter(cmd.Why == Why.NodeLost && _started ? RunMeteredV1.Node : RunMeteredV1.Job, now, cmd.Metadata);
        }
    }

    /// <summary>The node failed the order before its job started, for its own reason: queued again, or ended once it has had its attempts.</summary>
    private void FailedOnTheNode(string reason, string? factId, DateTime now, IDictionary<string, string> metadata)
    {
        if (_heldTo is { } heldTo)
        {
            RaiseEvent(new JobFailedV1(Bounded($"{reason}; it can run only on {heldTo}, the node its account's store is on, so it was not queued for another node and nothing was billed: {(ImageTooLargeReasons.Contains(reason) ? SmallerImage : $"once {heldTo} can run it, order it again")}"), now, Metadata(metadata)));
            Meter(RunMeteredV1.Job, now, metadata);
        }
        else if (_attempt < MaxAttempts)
            RaiseEvent(new JobRequeuedV1(_nodeId!, factId, reason, _attempt + 1, now, Metadata(metadata)));
        else
        {
            RaiseEvent(new JobFailedV1(Bounded($"{reason}; it was placed on {_attempt} nodes and none could run it, so nothing was billed: {(ImageTooLargeReasons.Contains(reason) ? SmallerImage : "order it again later")}"), now, Metadata(metadata)));
            Meter(RunMeteredV1.Job, now, metadata);
        }
    }

    /// <summary>The process manager ends an order whose node was asked to stop it and did not confirm within the grace.</summary>
    public void EndUnconfirmedStop(EndUnconfirmedStop cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!IsLive || _stopping is null || !Ours(cmd.TenantId)) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        RaiseEvent(new JobStoppedV1(Bounded(_stopping + UnconfirmedSuffix), now, Metadata(cmd.Metadata)));
        Meter(RunMeteredV1.Client, now, cmd.Metadata, billedUntil: _stopAskedAt);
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
        if (factType == "InputsFetched" && _started) return;
        if (factType == "JobListening" && (_port is null || !_started || _listening)) return;
        var now = CommandTime.AppliesOf(metadata) ?? utcNow;
        if (factType == "JobListening")
        {
            RaiseEvent(new JobListeningV1(nodeId, factId, _port!.Value, now, new Dictionary<string, string>(metadata) { ["$correlationId"] = _id, ["tenant-id"] = _tenantId }));
            return;
        }
        if (factType == "JobFailed" && !_started && _stopping is null && NodeSideReason(fact) is { } reason)
        {
            FailedOnTheNode(reason, factId, now, metadata);
            return;
        }
        RaiseEvent(new NodeFactReportedV1(nodeId, factId, factType, fact, now, new Dictionary<string, string>(metadata) { ["$correlationId"] = _id, ["tenant-id"] = _tenantId }));
        if (_phase == Ended) Meter(CauseOf(factType, fact), now, metadata);
    }

    /// <summary>
    /// What a node's terminal fact says ended the order: the job's own end, its client's stop, or the node's own reason after the
    /// start (a stop nobody asked for, or a failure the node names as its own), which bills nothing (Windlet.Ui#94, decision 14).
    /// </summary>
    private string CauseOf(string factType, string fact) => factType switch
    {
        "JobStopped" when _stopping is not null => RunMeteredV1.Client,
        "JobStopped" when _started => RunMeteredV1.Node,
        "JobFailed" when _started && NodeSideReason(fact) is not null => RunMeteredV1.Node,
        _ => RunMeteredV1.Job
    };

    /// <summary>
    /// The order's end, metered in the same append (Windlet.Ui#94, decision 16): whole seconds from its start to its end,
    /// billed at its receipt's price unless its node ended it or it ran on a node of its own account's (Windlet.Ui#173: then at no price, its
    /// seconds still metered), and only up to <paramref name="billedUntil"/> when one is given (a
    /// stop its node never confirmed, decision 19), the amount rounded once to whole millionths. Raised only by an end, and an order
    /// ends once, so it is metered once.
    /// </summary>
    private void Meter(string cause, DateTime endedAt, IDictionary<string, string> metadata, DateTime? billedUntil = null)
    {
        long WholeSeconds(DateTime until) => _startedAt is { } started ? Math.Max(0, (long)Math.Floor((until - started).TotalSeconds)) : 0;
        var seconds = WholeSeconds(endedAt);
        var billed = cause == RunMeteredV1.Node ? 0 : Math.Min(seconds, billedUntil is { } until ? WholeSeconds(until) : seconds);
        var price = _onOwnNode ? 0m : _pricePerSecond;
        var amount = (long)Math.Round(billed * price * 1_000_000m, MidpointRounding.AwayFromZero);
        RaiseEvent(new RunMeteredV1(seconds, billed, cause, price, amount, _currency, _nodeId, _startedAt, endedAt, Metadata(metadata)));
    }

    public void StoreOutput(StoreJobOutput cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_output != OutputPending || !Ours(cmd.TenantId) || cmd.Bytes < 0 || cmd.Seconds < 0) return;
        var now = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        var metadata = Metadata(cmd.Metadata);
        if (cmd.Store is not null && (cmd.Archive is null || !OnItsNode(cmd.Store) || cmd.Sha256 is not { } hash || !Sha256Hex(hash))) return;
        if (cmd.Archive is { } archive)
        {
            var archived = (cmd.Files ?? []).Take(MaxFiles).Select(f => new ArchivedFile(f.Path, f.Bytes, f.Offset)).ToList();
            if (cmd.Store is { } store)
                RaiseEvent(new OutputsStoredV3(cmd.Bytes, archived.Take(ListedFilesPerEvent).ToList(), archived.Count, cmd.FilesTruncated, cmd.Seconds, archive, store, cmd.Sha256!.ToLowerInvariant(), now, metadata));
            else
                RaiseEvent(new OutputsStoredV2(cmd.Bytes, archived.Take(ListedFilesPerEvent).ToList(), archived.Count, cmd.FilesTruncated, cmd.Seconds, archive, now, metadata));
            for (var from = ListedFilesPerEvent; from < archived.Count; from += ListedFilesPerEvent)
                RaiseEvent(new OutputListedV2(from, archived.Skip(from).Take(ListedFilesPerEvent).ToList(), now, Metadata(cmd.Metadata)));
            return;
        }
        var files = (cmd.Files ?? []).Take(MaxFiles).Select(f => new OutputFile(f.Path, f.Bytes)).ToList();
        RaiseEvent(new OutputsStoredV1(cmd.Bytes, files.Take(ListedFilesPerEvent).ToList(), files.Count, cmd.FilesTruncated, cmd.Seconds, now, metadata));
        for (var from = ListedFilesPerEvent; from < files.Count; from += ListedFilesPerEvent)
            RaiseEvent(new OutputListedV1(from, files.Skip(from).Take(ListedFilesPerEvent).ToList(), now, Metadata(cmd.Metadata)));
    }

    private static bool OwnStore(string store) =>
        store.Length <= 256 && store.IndexOf(':') is var colon and > 0
        && (store[..colon] is "s3" or "azure-blob"
            ? Uri.TryCreate(store[(colon + 1)..], UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0
            : LocalStoreNode(store) is not null);

    /// <summary>One of the account's own stores, and, on a node's own disk, the disk of the node the order is held to.</summary>
    private bool OnItsNode(string store) => OwnStore(store) && (LocalStoreNode(store) is not { } node || node == _heldTo);

    /// <summary>The node a store on a node's own disk names, <c>local:&lt;node&gt;:/&lt;path&gt;</c> (Windlet.Ui#288), or null when it is not one.</summary>
    private static string? LocalStoreNode(string store)
    {
        if (store.Length > 256 || !store.StartsWith("local:", StringComparison.Ordinal)) return null;
        var rest = store["local:".Length..];
        var colon = rest.IndexOf(':');
        if (colon <= 0 || !NodeIds.NameShape.IsMatch(rest[..colon])) return null;
        var path = rest[(colon + 1)..];
        return path.Length > 1 && path[0] == '/' && path.Split('/').Skip(1).All(p => p.Length > 0 && p is not ("." or "..")) ? rest[..colon] : null;
    }

    private static bool Sha256Hex(string hash) => hash.Length == 64 && hash.All(Uri.IsHexDigit);

    public void FailOutput(FailJobOutput cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_output != OutputPending || !Ours(cmd.TenantId) || !OutputFailureReasons.Contains(cmd.Reason)) return;
        RaiseEvent(new OutputFailedV1(cmd.Reason, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, Metadata(cmd.Metadata)));
    }

    public void ForgetOutput(ForgetJobOutput cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_output != OutputStored || !Ours(cmd.TenantId)) return;
        RaiseEvent(new OutputForgottenV1(CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, Metadata(cmd.Metadata)));
    }

    /// <summary>
    /// The order's own value of how long its output, and what it lands, is kept (Windlet.Ui#248): Days or Until, never both; neither gives it back to
    /// the account's. Only an order taken with a disk, whose output has not failed or been forgotten; the same value again records nothing.
    /// </summary>
    public void SetOutputKeep(SetJobOutputKeep cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || !Ours(cmd.TenantId) || _diskBytes is null || _output is OutputFailed or OutputForgotten) return;
        if (cmd.Days is not null && cmd.Until is not null || cmd.Days is < 0 or > KeepDaysMost) return;
        var until = cmd.Until?.ToUniversalTime();
        if (_keep == (cmd.Days, until)) return;
        RaiseEvent(new OutputKeepSetV1(cmd.Days, until, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, Metadata(cmd.Metadata)));
    }

    /// <summary>
    /// The name a person gives one file of the stored output (Windlet.Ui#252), by its path as the output lists it: only a relative path, the
    /// name bounded as <see cref="InputText"/> bounds it; a blank one gives the file back its made name. A name that cannot be kept, a new
    /// file past <see cref="MaxFiles"/> named, or the name it holds already records nothing.
    /// </summary>
    public void NameOutputFile(SetJobOutputName cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || !Ours(cmd.TenantId) || _output != OutputStored || !IsRelativePath(cmd.Path)) return;
        var name = InputText.Sanitise(cmd.Name, OutputNameMaxLength);
        if (name is null && !IsBlank(cmd.Name)) return;
        if (_names.TryGetValue(cmd.Path, out var held) ? held == name : name is null) return;
        if (held is null && _names.Count >= MaxFiles) return;
        RaiseEvent(new OutputFileNamedV1(cmd.Path, name, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, Metadata(cmd.Metadata)));
    }

    private void Apply(OutputFileNamedV1 evt)
    {
        if (evt.Name is null) _names.Remove(evt.Path);
        else _names[evt.Path] = evt.Name;
    }

    /// <summary>
    /// Results a person or their agent set on the ended order (Windlet.Ui#271), a results.md of Bytes the edge stored beside its output, at most
    /// <see cref="ResultsMaxBytes"/>; Bytes 0 clears them. Each set is recorded, the same size again too, since its text may differ; clearing none, or a command stamped no later than the last set (a redelivery, or one replaced since), records nothing.
    /// </summary>
    public void SetResults(RecordOrderResults cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (!Exists || !Ours(cmd.TenantId) || _phase != Ended || cmd.Bytes is < 0 or > ResultsMaxBytes) return;
        if (cmd.Bytes == 0 && _resultsBytes == 0) return;
        var at = CommandTime.AppliesOf(cmd.Metadata) ?? utcNow;
        if (at <= _resultsAt) return;
        RaiseEvent(new OrderResultsSetV1(cmd.Bytes, at, Metadata(cmd.Metadata)));
    }

    private static bool IsRelativePath(string? path) =>
        !string.IsNullOrEmpty(path) && path.Length <= OutputPathMaxLength && !path.Contains('\\') && !path.Any(char.IsControl)
        && path.Split('/').All(segment => segment is not ("" or "." or ".."));

    private static bool IsBlank(string? text) => text is null || text.All(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == (char)0xFEFF);

    /// <summary>The platform deleted the stored output because it was kept as long as it was to be: forgotten, once, with the reason.</summary>
    public void ExpireOutput(ExpireJobOutput cmd, DateTime utcNow)
    {
        Ensure.NotNull(cmd, nameof(cmd));
        Ensure.NotNull(cmd.Metadata, nameof(cmd.Metadata));
        if (_output != OutputStored || !Ours(cmd.TenantId)) return;
        var reason = InputText.Sanitise(cmd.Reason, ExpiredReasonMaxLength);
        if (reason is null) return;
        RaiseEvent(new OutputExpiredV1(reason, CommandTime.AppliesOf(cmd.Metadata) ?? utcNow, Metadata(cmd.Metadata)));
    }

    /// <summary>A node that lives on past its job's failure says it still stores what the job left; one that is stopping, restarted or on an earlier build says nothing and stores nothing.</summary>
    private static bool OutputFollows(NodeFactReportedV1 evt)
    {
        if (evt.FactType != "JobFailed") return false;
        try
        {
            return System.Text.Json.Nodes.JsonNode.Parse(evt.Fact)?["data"]?["output_follows"] is System.Text.Json.Nodes.JsonValue value
                && value.TryGetValue<bool>(out var follows) && follows;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private static string? NodeSideReason(string fact)
    {
        try
        {
            return System.Text.Json.Nodes.JsonNode.Parse(fact)?["data"]?["reason"] is System.Text.Json.Nodes.JsonValue value
                && value.TryGetValue<string>(out var reason) && (NodeSideReasons.Contains(reason) || (reason.StartsWith(InputNotFetchedPrefix, StringComparison.Ordinal) && InputText.Sanitise(reason, InputNotFetchedMaxLength) is not null)) ? Bounded(reason) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private bool Ours(string? tenantId) => string.Equals(_tenantId, tenantId, StringComparison.Ordinal);

    /// <summary>
    /// The metadata of a fact the market decides on the process manager's command: the order's stream and its account, never the
    /// command's own, and the command's sender (Windlet.Ui#48) with the key an agent sent it with (Windlet.Ui#184), so the fact still says who caused it.
    /// </summary>
    private Dictionary<string, string> Metadata(IDictionary<string, string> command)
    {
        var metadata = new Dictionary<string, string> { ["$correlationId"] = _id, ["tenant-id"] = _tenantId, ["source"] = "market" };
        foreach (var key in SenderKeys)
            if (command.TryGetValue(key, out var value)) metadata[key] = value;
        return metadata;
    }

    private static readonly string[] SenderKeys = ["sender-id", "sender-kind", "sender-key", "sender-key-label"];

    private static string Bounded(string reason) => InputText.Sanitise(reason, ReasonMaxLength) ?? "ended by the market";
}
