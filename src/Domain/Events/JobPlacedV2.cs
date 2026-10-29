namespace Domain.Events;

public class JobPlacedV2 : Evento.Event
{
    public JobPlacedV2(string nodeId, string node, string nodeTenantId, string device, long diskBytes, DateTime placedAt, IDictionary<string, string> metadata)
    {
        NodeId = nodeId;
        Node = node;
        NodeTenantId = nodeTenantId;
        Device = device;
        DiskBytes = diskBytes;
        PlacedAt = placedAt;
        Metadata = metadata;
    }

    public string NodeId { get; }
    public string Node { get; }
    public string NodeTenantId { get; }
    public string Device { get; }
    public long DiskBytes { get; }
    public DateTime PlacedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
