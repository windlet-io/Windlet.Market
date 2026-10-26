namespace Domain.Events;

/// <summary>An administrator retired the node: its key opens nothing and it never comes back; the name stays its own.</summary>
public class NodeRetiredV1 : Evento.Event
{
    public NodeRetiredV1(DateTime retiredAt, IDictionary<string, string> metadata)
    {
        RetiredAt = retiredAt;
        Metadata = metadata;
    }

    public DateTime RetiredAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
