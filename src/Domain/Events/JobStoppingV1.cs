namespace Domain.Events;

/// <summary>The node running the order is asked to stop it; the node's JobStopped ends it, or the market does after a grace.</summary>
public class JobStoppingV1 : Evento.Event
{
    public JobStoppingV1(string reason, DateTime askedAt, IDictionary<string, string> metadata)
    {
        Reason = reason;
        AskedAt = askedAt;
        Metadata = metadata;
    }

    public string Reason { get; }
    public DateTime AskedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
