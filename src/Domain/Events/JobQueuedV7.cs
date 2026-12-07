namespace Domain.Events;

/// <summary>
/// An order taken with a port (Windlet.Ui#104): the one port its job answers on and the address the gateway answers it at, as the edge wrote
/// it, and what JobQueuedV6 records when it also asks for a network. It always has a disk, for what it downloads and works on.
/// </summary>
public class JobQueuedV7 : Evento.Event
{
    public JobQueuedV7(string tenantId, string size, string image, IList<string> args, int? deadlineSeconds, long memoryBytes, string computeApi,
        string? computeVersion, long? hostMemoryBytes, long diskBytes, long? imageBytes, IList<string> inputs, string? network, IList<string>? sites, int port, string endpoint,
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
    public int Port { get; }
    public string Endpoint { get; }
    public decimal PricePerSecond { get; }
    public string Currency { get; }
    public string? SenderId { get; }
    public string? SenderKind { get; }
    public DateTime QueuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
