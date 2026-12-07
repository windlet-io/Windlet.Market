namespace Domain.Events;

/// <summary>
/// The order's job first answered on its port, as the node running it told (Windlet.Ui#104): one fact, told once, recorded on the order's
/// stream. Whether it goes on answering, and how much it carries, is telemetry.
/// </summary>
public class JobListeningV1 : Evento.Event
{
    public JobListeningV1(string nodeId, string factId, int port, DateTime listeningAt, IDictionary<string, string> metadata)
    {
        NodeId = nodeId;
        FactId = factId;
        Port = port;
        ListeningAt = listeningAt;
        Metadata = metadata;
    }

    public string NodeId { get; }
    /// <summary>The CloudEvent's own id: a fact told again carries the same one.</summary>
    public string FactId { get; }
    public int Port { get; }
    public DateTime ListeningAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
