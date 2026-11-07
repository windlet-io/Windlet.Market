namespace Domain.Events;

/// <summary>
/// An order by size taken with the floors a node must meet to be given it (behavioralstate/spec#287): the room the node can pull an image
/// into (<see cref="ImageRoomFloorBytes"/>) and the speed its link measured (<see cref="DownloadFloorBytesPerSecond"/>), as its size held
/// them when it was taken, with every field the eighth version carries when the order has it. An order taken while its size has neither
/// floor stays on the version it always was.
/// </summary>
public class JobQueuedV10 : Evento.Event
{
    public JobQueuedV10(string tenantId, string size, string image, IList<string> args, int? deadlineSeconds, long memoryBytes, string computeApi,
        string? computeVersion, long? hostMemoryBytes, long? diskBytes, long? imageBytes, long? imageRoomFloorBytes, long? downloadFloorBytesPerSecond, IList<string> inputs, string? network, IList<string>? sites, int? port, string? endpoint, bool land,
        decimal pricePerSecond, string currency, string? senderId, string? senderKind, DateTime queuedAt, IDictionary<string, string> metadata)
    {
        TenantId = tenantId;
        Size = size;
        Image = image;
        Args = args;
        DeadlineSeconds = deadlineSeconds;
        MemoryBytes = memoryBytes;
        ComputeApi = computeApi;
        ComputeVersion = computeVersion;
        HostMemoryBytes = hostMemoryBytes;
        DiskBytes = diskBytes;
        ImageRoomFloorBytes = imageRoomFloorBytes;
        DownloadFloorBytesPerSecond = downloadFloorBytesPerSecond;
        ImageBytes = imageBytes;
        Inputs = inputs;
        Network = network;
        Sites = sites;
        Port = port;
        Endpoint = endpoint;
        Land = land;
        PricePerSecond = pricePerSecond;
        Currency = currency;
        SenderId = senderId;
        SenderKind = senderKind;
        QueuedAt = queuedAt;
        Metadata = metadata;
    }

    public string TenantId { get; }
    public string Size { get; }
    public string Image { get; }
    public IList<string> Args { get; }
    public int? DeadlineSeconds { get; }
    public long MemoryBytes { get; }
    public string ComputeApi { get; }
    public string? ComputeVersion { get; }
    public long? HostMemoryBytes { get; }
    public long? DiskBytes { get; }
    public long? ImageRoomFloorBytes { get; }
    public long? DownloadFloorBytesPerSecond { get; }
    public long? ImageBytes { get; }
    public IList<string> Inputs { get; }
    public string? Network { get; }
    public IList<string>? Sites { get; }
    public int? Port { get; }
    public string? Endpoint { get; }
    public bool Land { get; }
    public decimal PricePerSecond { get; }
    public string Currency { get; }
    public string? SenderId { get; }
    public string? SenderKind { get; }
    public DateTime QueuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
