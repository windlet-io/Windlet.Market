namespace Domain.Events;

/// <summary>
/// An order taken whose size has a host memory floor: what to run, the floors a device must meet to run it, the host memory its
/// node must give it, and the receipt it is billed at, fixed now. An order whose size has no host memory floor is taken with
/// <see cref="JobQueuedV1"/>, which says all of it.
/// </summary>
public class JobQueuedV2 : Evento.Event
{
    public JobQueuedV2(string tenantId, string size, string image, IList<string> args, int? deadlineSeconds, long memoryBytes, string computeApi,
        string? computeVersion, long? hostMemoryBytes, decimal pricePerSecond, string currency, string? senderId, string? senderKind, DateTime queuedAt,
        IDictionary<string, string> metadata)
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
    /// <summary>The host memory the node must give the job's container: a node that gives less is never chosen for it.</summary>
    public long? HostMemoryBytes { get; }
    public decimal PricePerSecond { get; }
    public string Currency { get; }
    /// <summary>Who placed it, as the edge read the credential: a person, their agent, or the platform.</summary>
    public string? SenderId { get; }
    public string? SenderKind { get; }
    public DateTime QueuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
