namespace Domain.Events;

/// <summary>An administrator opened the node to the market: orders may be placed on it from now.</summary>
public class NodeOpenedV1 : Evento.Event
{
    public NodeOpenedV1(DateTime openedAt, IDictionary<string, string> metadata)
    {
        OpenedAt = openedAt;
        Metadata = metadata;
    }

    public DateTime OpenedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
