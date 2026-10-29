namespace Domain.Events;

public class OutputFailedV1 : Evento.Event
{
    public OutputFailedV1(string reason, DateTime failedAt, IDictionary<string, string> metadata)
    {
        Reason = reason;
        FailedAt = failedAt;
        Metadata = metadata;
    }

    public string Reason { get; }
    public DateTime FailedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
