namespace Domain.Events;

/// <summary>
/// An order taken with a network (Windlet.Ui#104): what it asked for, and the sites the platform lets a job reach as the edge read them
/// when the order was taken, so what the job reaches is fixed. It always has a disk, for what it downloads. Its image's size is
/// null for an image elsewhere. V5 is held for Windlet.Ui#94.
/// </summary>
public class JobQueuedV6 : Evento.Event
{
    public JobQueuedV6(string tenantId, string size, string image, IList<string> args, int? deadlineSeconds, long memoryBytes, string computeApi,
        string? computeVersion, long? hostMemoryBytes, long diskBytes, long? imageBytes, IList<string> inputs, string network, IList<string> sites,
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
    public string Network { get; }
    public IList<string> Sites { get; }
    public decimal PricePerSecond { get; }
    public string Currency { get; }
    public string? SenderId { get; }
    public string? SenderKind { get; }
    public DateTime QueuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
