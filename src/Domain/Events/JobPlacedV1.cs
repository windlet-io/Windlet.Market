namespace Domain.Events;

/// <summary>The market's process manager placed the order on a device of a node: the node is told to run it. The node may be another account's.</summary>
public class JobPlacedV1 : Evento.Event
{
    public JobPlacedV1(string nodeId, string node, string nodeTenantId, string device, DateTime placedAt, IDictionary<string, string> metadata)
    {
        NodeId = nodeId;
        Node = node;
        NodeTenantId = nodeTenantId;
        Device = device;
        PlacedAt = placedAt;
        Metadata = metadata;
    }

    public string NodeId { get; }
    /// <summary>The node's name, unique on its account.</summary>
    public string Node { get; }
    public string NodeTenantId { get; }
    public string Device { get; }
    public DateTime PlacedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
