namespace Domain.Events;

/// <summary>
/// An order taken by an offer or a filter (behavioralstate/spec#252): what it asked for (<see cref="Asked"/>, the offer's or the filter's id
/// on the menu), the offers it accepts, each at its price per second as the order was queued with its disk included, and the floors of
/// what it asked for, with every field the earlier versions carry when the order has it. It names no size: an order by size stays on
/// the version it always was. A menu change after this never moves it: the prices are the ones fixed here. Until its placement sets a
/// price (spec#253), it is billed at the highest accepted price, the one its account's cap holds.
/// </summary>
public class JobQueuedV9 : Evento.Event
{
    public JobQueuedV9(string tenantId, string asked, IList<AcceptedOffer> accepted, string image, IList<string> args, int? deadlineSeconds, long memoryBytes,
        string computeApi, string? computeVersion, long? hostMemoryBytes, long? diskBytes, long? imageBytes, IList<string> inputs, string? network, IList<string>? sites,
        int? port, string? endpoint, bool land, string currency, string? senderId, string? senderKind, DateTime queuedAt, IDictionary<string, string> metadata)
    {
        TenantId = tenantId;
        Asked = asked;
        Accepted = accepted;
        Image = image;
        Args = args;
        DeadlineSeconds = deadlineSeconds;
        MemoryBytes = memoryBytes;
        ComputeApi = computeApi;
        ComputeVersion = computeVersion;
        HostMemoryBytes = hostMemoryBytes;
        DiskBytes = diskBytes;
        ImageBytes = imageBytes;
        Inputs = inputs;
        Network = network;
        Sites = sites;
        Port = port;
        Endpoint = endpoint;
        Land = land;
        Currency = currency;
        SenderId = senderId;
        SenderKind = senderKind;
        QueuedAt = queuedAt;
        Metadata = metadata;
    }

    public string TenantId { get; }
    public string Asked { get; }
    public IList<AcceptedOffer> Accepted { get; }
    public string Image { get; }
    public IList<string> Args { get; }
    public int? DeadlineSeconds { get; }
    public long MemoryBytes { get; }
    public string ComputeApi { get; }
    public string? ComputeVersion { get; }
    public long? HostMemoryBytes { get; }
    public long? DiskBytes { get; }
    public long? ImageBytes { get; }
    public IList<string> Inputs { get; }
    public string? Network { get; }
    public IList<string>? Sites { get; }
    public int? Port { get; }
    public string? Endpoint { get; }
    public bool Land { get; }
    public string Currency { get; }
    public string? SenderId { get; }
    public string? SenderKind { get; }
    public DateTime QueuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
