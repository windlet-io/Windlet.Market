namespace Domain.Events;

/// <summary>
/// The order asked that what its job moves into /land reaches the account's storage as it runs (spec#218). It is raised beside the order's
/// JobQueued, as InputsResolvedV1 is, so an order that asks for nothing stays on the versions it always was and the JobQueued versions
/// need not carry it.
/// </summary>
public class LandingAskedV1 : Evento.Event
{
    public LandingAskedV1(DateTime askedAt, IDictionary<string, string> metadata)
    {
        AskedAt = askedAt;
        Metadata = metadata;
    }

    public DateTime AskedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
