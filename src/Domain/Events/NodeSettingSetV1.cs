namespace Domain.Events;

/// <summary>One of the node's settings was set by its account; a null value put it back to the machine's own.</summary>
public class NodeSettingSetV1 : Evento.Event
{
    public NodeSettingSetV1(string name, long? value, DateTime setAt, IDictionary<string, string> metadata)
    {
        Name = name;
        Value = value;
        SetAt = setAt;
        Metadata = metadata;
    }

    public string Name { get; }
    public long? Value { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
