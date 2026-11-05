namespace Domain.Events;

/// <summary>
/// An order by an offer or a filter placed on a card of a model it accepts (behavioralstate/spec#253): the node and the device as V2 records
/// them, the offer the card sells as, its model's display name and the price per second that offer had when the order was queued, its disk
/// included, which the order is billed at from here. A requeued order's next placement records its own. An order by size stays on V1 and V2.
/// </summary>
public class JobPlacedV3 : Evento.Event
{
    public JobPlacedV3(string nodeId, string node, string nodeTenantId, string device, long? diskBytes, string offer, string model, decimal pricePerSecond, DateTime placedAt,
        IDictionary<string, string> metadata)
    {
        NodeId = nodeId;
        Node = node;
        NodeTenantId = nodeTenantId;
        Device = device;
        DiskBytes = diskBytes;
        Offer = offer;
        Model = model;
        PricePerSecond = pricePerSecond;
        PlacedAt = placedAt;
        Metadata = metadata;
    }

    public string NodeId { get; }
    public string Node { get; }
    public string NodeTenantId { get; }
    public string Device { get; }
    public long? DiskBytes { get; }
    public string Offer { get; }
    public string Model { get; }
    public decimal PricePerSecond { get; }
    public DateTime PlacedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
