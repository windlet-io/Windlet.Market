namespace Domain.Events;

/// <summary>The node came up (its first report, or one after it was lost) or was lost (silent past the bound).</summary>
public class NodeStateChangedV1 : Evento.Event
{
    public NodeStateChangedV1(string state, DateTime changedAt, IDictionary<string, string> metadata)
    {
        State = state;
        ChangedAt = changedAt;
        Metadata = metadata;
    }

    /// <summary>up or lost.</summary>
    public string State { get; }
    public DateTime ChangedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
