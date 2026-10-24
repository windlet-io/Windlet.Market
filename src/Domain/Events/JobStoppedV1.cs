namespace Domain.Events;

/// <summary>
/// The market ended the order as stopped: stopped by its client before it was placed, or a stop its node never confirmed.
/// A node's own JobStopped is a <see cref="NodeFactReportedV1"/>.
/// </summary>
public class JobStoppedV1 : Evento.Event
{
    public JobStoppedV1(string reason, DateTime endedAt, IDictionary<string, string> metadata)
    {
        Reason = reason;
        EndedAt = endedAt;
        Metadata = metadata;
    }

    public string Reason { get; }
    public DateTime EndedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
