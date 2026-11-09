namespace Domain.Events;

/// <summary>The node opened to the market, by whoever may send open-node or by its claim on an account: orders may be placed on it from now.</summary>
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
