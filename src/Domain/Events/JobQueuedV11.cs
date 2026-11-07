namespace Domain.Events;

/// <summary>
/// An order by an offer or a filter taken with the floors a node must meet to be given it (behavioralstate/spec#287): the room the node can
/// pull an image into and the speed its link measured, those of the size the offer's device memory makes it, with every field the ninth
/// version carries. An order taken while that size has neither floor stays on the ninth.
/// </summary>
public class JobQueuedV11 : Evento.Event
{
    public JobQueuedV11(string tenantId, string asked, IList<AcceptedOffer> accepted, string image, IList<string> args, int? deadlineSeconds, long memoryBytes,
        string computeApi, string? computeVersion, long? hostMemoryBytes, long? diskBytes, long? imageBytes, long? imageRoomFloorBytes, long? downloadFloorBytesPerSecond, IList<string> inputs, string? network, IList<string>? sites,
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
        ImageRoomFloorBytes = imageRoomFloorBytes;
        DownloadFloorBytesPerSecond = downloadFloorBytesPerSecond;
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
    public long? ImageRoomFloorBytes { get; }
    public long? DownloadFloorBytesPerSecond { get; }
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
