namespace Domain.Events;

/// <summary>The order's stored output was deleted by the platform because it was kept as long as it was to be (Windlet.Ui#248): it is forgotten, as by forget-job-output, and Reason says after how long and by whose value.</summary>
public class OutputExpiredV1 : Evento.Event
{
    public OutputExpiredV1(string reason, DateTime expiredAt, IDictionary<string, string> metadata)
    {
        Reason = reason;
        ExpiredAt = expiredAt;
        Metadata = metadata;
    }

    public string Reason { get; }
    public DateTime ExpiredAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
