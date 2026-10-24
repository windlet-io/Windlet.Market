namespace Domain.Events;

/// <summary>
/// A fact the node that runs the order told about it (ImagePulling, ImagePulled, JobStarted, JobFinished, JobFailed, JobStopped):
/// the CloudEvent verbatim, re-told on the ordering account's stream as it is. ReportedAt is the platform's clock, the one the bill
/// is measured by; the node's own time stays inside the fact.
/// </summary>
public class NodeFactReportedV1 : Evento.Event
{
    public NodeFactReportedV1(string nodeId, string factId, string factType, string fact, DateTime reportedAt, IDictionary<string, string> metadata)
    {
        NodeId = nodeId;
        FactId = factId;
        FactType = factType;
        Fact = fact;
        ReportedAt = reportedAt;
        Metadata = metadata;
    }

    public string NodeId { get; }
    /// <summary>The CloudEvent's own id: a fact told again carries the same one.</summary>
    public string FactId { get; }
    public string FactType { get; }
    /// <summary>The CloudEvent as JSON.</summary>
    public string Fact { get; }
    public DateTime ReportedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
