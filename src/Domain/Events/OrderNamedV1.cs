namespace Domain.Events;

/// <summary>What the order is for, in its sender's words, from run-job's Name (Windlet.Ui#281): a short line the account reads its orders by.</summary>
public class OrderNamedV1 : Evento.Event
{
    public OrderNamedV1(string name, DateTime namedAt, IDictionary<string, string> metadata)
    {
        Name = name;
        NamedAt = namedAt;
        Metadata = metadata;
    }

    public string Name { get; }
    public DateTime NamedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
