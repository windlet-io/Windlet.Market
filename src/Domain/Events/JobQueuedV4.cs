namespace Domain.Events;

/// <summary>
/// An order taken with its image's size, which the edge read from the platform's registry: what market-pm holds a node's image bound
/// to. Its disk is null on an order taken without one.
/// </summary>
public class JobQueuedV4 : Evento.Event
{
    public JobQueuedV4(string tenantId, string size, string image, IList<string> args, int? deadlineSeconds, long memoryBytes, string computeApi,
        string? computeVersion, long? hostMemoryBytes, long? diskBytes, long imageBytes, IList<string> inputs, decimal pricePerSecond, string currency,
        string? senderId, string? senderKind, DateTime queuedAt, IDictionary<string, string> metadata)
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
    public long ImageBytes { get; }
    public IList<string> Inputs { get; }
    public decimal PricePerSecond { get; }
    public string Currency { get; }
    public string? SenderId { get; }
    public string? SenderKind { get; }
    public DateTime QueuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
