namespace Domain.Events;

/// <summary>An order's inputs as InputsResolvedV1, each naming the account's own store it is read from, or none for the platform's (Windlet.Ui#288).</summary>
public class InputsResolvedV2 : Evento.Event
{
    public InputsResolvedV2(IList<ResolvedInputV2> inputs, DateTime resolvedAt, IDictionary<string, string> metadata)
    {
        Inputs = inputs;
        ResolvedAt = resolvedAt;
        Metadata = metadata;
    }

    public IList<ResolvedInputV2> Inputs { get; }
    public DateTime ResolvedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
