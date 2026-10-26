namespace Domain.Events;

/// <summary>An administrator closed the node to the market: no order is placed on it from now; the ones running on it run to their end.</summary>
public class NodeClosedV1 : Evento.Event
{
    public NodeClosedV1(DateTime closedAt, IDictionary<string, string> metadata)
    {
        ClosedAt = closedAt;
        Metadata = metadata;
    }

    public DateTime ClosedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
