namespace Domain.Events;

public class InputsResolvedV1 : Evento.Event
{
    public InputsResolvedV1(IList<ResolvedInput> inputs, DateTime resolvedAt, IDictionary<string, string> metadata)
    {
        Inputs = inputs;
        ResolvedAt = resolvedAt;
        Metadata = metadata;
    }

    public IList<ResolvedInput> Inputs { get; }
    public DateTime ResolvedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
