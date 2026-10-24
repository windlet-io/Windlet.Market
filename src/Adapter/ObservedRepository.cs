using Evento;

namespace Adapter;

/// <summary>
/// The store, with every event it saves applied to the market's view once the save succeeded: the Worker and the clock write
/// through it, so the clock reads what was written, and nothing the store refused.
/// </summary>
public sealed class ObservedRepository(IDomainRepository inner, MarketView view) : IDomainRepository
{
    public IEnumerable<Event> Save<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate
    {
        var events = aggregate.UncommitedEvents().ToList();
        var id = aggregate.AggregateId;
        var saved = inner.Save(aggregate);
        foreach (var evt in events) view.Apply(id, evt);
        return saved;
    }

    public async Task<IEnumerable<Event>> SaveAsync<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate
    {
        var events = aggregate.UncommitedEvents().ToList();
        var id = aggregate.AggregateId;
        var saved = await inner.SaveAsync(aggregate);
        foreach (var evt in events) view.Apply(id, evt);
        return saved;
    }

    public TResult GetById<TResult>(string correlationId) where TResult : IAggregate, new() => inner.GetById<TResult>(correlationId);

    public TResult GetById<TResult>(string correlationId, int eventsToLoad) where TResult : IAggregate, new() => inner.GetById<TResult>(correlationId, eventsToLoad);

    public void DeleteAggregate<TAggregate>(string correlationId, bool hard) => inner.DeleteAggregate<TAggregate>(correlationId, hard);
}
