namespace Domain.Events;

/// <summary>An order taken: what to run, the floors a device must meet to run it, and the receipt it is billed at, fixed now.</summary>
public class JobQueuedV1 : Evento.Event
{
    public JobQueuedV1(string tenantId, string size, string image, IList<string> args, int? deadlineSeconds, long memoryBytes, string computeApi,
        string? computeVersion, decimal pricePerSecond, string currency, string? senderId, string? senderKind, DateTime queuedAt, IDictionary<string, string> metadata)
    {
        TenantId = tenantId;
        Size = size;
        Image = image;
        Args = args;
        DeadlineSeconds = deadlineSeconds;
        MemoryBytes = memoryBytes;
        ComputeApi = computeApi;
        ComputeVersion = computeVersion;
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
    /// <summary>How long the job may run once started; while unplaced, how long the order waits for a node.</summary>
    public int? DeadlineSeconds { get; }
    public long MemoryBytes { get; }
    public string ComputeApi { get; }
    public string? ComputeVersion { get; }
    public decimal PricePerSecond { get; }
    public string Currency { get; }
    /// <summary>Who placed it, as the edge read the credential: a person, their agent, or the platform.</summary>
    public string? SenderId { get; }
    public string? SenderKind { get; }
    public DateTime QueuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
