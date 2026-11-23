namespace Domain.Events;

/// <summary>The market's process manager found the node open and up with nothing to run since <see cref="Since"/>, for longer than the platform allows: once for each idle stretch.</summary>
public class NodeIdledV1 : Evento.Event
{
    public NodeIdledV1(DateTime since, DateTime idledAt, IDictionary<string, string> metadata)
    {
        Since = since;
        IdledAt = idledAt;
        Metadata = metadata;
    }

    /// <summary>Since when the node has had nothing to run, as the process manager told it.</summary>
    public DateTime Since { get; }
    public DateTime IdledAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
