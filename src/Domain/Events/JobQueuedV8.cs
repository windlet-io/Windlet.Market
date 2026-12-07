namespace Domain.Events;

/// <summary>
/// An order taken that asked to land its results (Windlet.Ui#108): what its job moves into /land reaches the account's storage as it runs, on
/// a node that offers that, and what JobQueuedV7 records when it also asks for a port or a network. It always has a disk, where a file
/// waits. An order that asks for nothing of the kind stays on the version it always was.
/// </summary>
public class JobQueuedV8 : Evento.Event
{
    public JobQueuedV8(string tenantId, string size, string image, IList<string> args, int? deadlineSeconds, long memoryBytes, string computeApi,
        string? computeVersion, long? hostMemoryBytes, long diskBytes, long? imageBytes, IList<string> inputs, string? network, IList<string>? sites, int? port, string? endpoint, bool land,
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
    public long DiskBytes { get; }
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
