namespace Domain.Events;

/// <summary>Results a person or their agent set on an ended order (Windlet.Ui#271), a results.md of Bytes the platform stores beside its output; Bytes 0 clears them.</summary>
public class OrderResultsSetV1 : Evento.Event
{
    public OrderResultsSetV1(long bytes, DateTime setAt, IDictionary<string, string> metadata)
    {
        Bytes = bytes;
        SetAt = setAt;
        Metadata = metadata;
    }

    public long Bytes { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
