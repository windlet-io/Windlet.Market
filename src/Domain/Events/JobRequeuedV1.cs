namespace Domain.Events;

/// <summary>
/// The order's node failed it before its job started, for a reason on the node's side (it stopped, restarted or was lost, its engine,
/// its device, its disk or its link let it down): the market queues it again as its next attempt, to be placed on another node.
/// The node is never given it again. The node's own fact, when it told one, is <see cref="FactId"/>, so a redelivery adds nothing.
/// </summary>
public class JobRequeuedV1 : Evento.Event
{
    public JobRequeuedV1(string nodeId, string? factId, string reason, int attempt, DateTime requeuedAt, IDictionary<string, string> metadata)
    {
        NodeId = nodeId;
        FactId = factId;
        Reason = reason;
        Attempt = attempt;
        RequeuedAt = requeuedAt;
        Metadata = metadata;
    }

    public string NodeId { get; }
    public string? FactId { get; }
    public string Reason { get; }
    public int Attempt { get; }
    public DateTime RequeuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
