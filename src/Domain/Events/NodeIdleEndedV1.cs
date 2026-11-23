namespace Domain.Events;

/// <summary>An order was placed on a node that was said idle: its idle stretch ended. A stretch that ends because the node closed, retired or was lost has no event of its own.</summary>
public class NodeIdleEndedV1 : Evento.Event
{
    public NodeIdleEndedV1(DateTime endedAt, IDictionary<string, string> metadata)
    {
        EndedAt = endedAt;
        Metadata = metadata;
    }

    public DateTime EndedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
