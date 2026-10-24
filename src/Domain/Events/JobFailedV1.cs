namespace Domain.Events;

/// <summary>
/// The market ended the order as failed, with its reason: no node took it before its deadline, or the node that ran it was lost.
/// A node's own JobFailed is a <see cref="NodeFactReportedV1"/>.
/// </summary>
public class JobFailedV1 : Evento.Event
{
    public JobFailedV1(string reason, DateTime endedAt, IDictionary<string, string> metadata)
    {
        Reason = reason;
        EndedAt = endedAt;
        Metadata = metadata;
    }

    public string Reason { get; }
    public DateTime EndedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
