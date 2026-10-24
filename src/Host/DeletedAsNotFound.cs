using Evento;
using KurrentDB.Client;

namespace Host;

/// <summary>
/// The store's repository with a deleted stream read as an aggregate that is not there: KurrentDB answers a tombstoned
/// stream with its own exception, which the market treats as it treats a stream that never was.
/// </summary>
public sealed class DeletedAsNotFound(IDomainRepository inner) : IDomainRepository
{
    public IEnumerable<Event> Save<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate => inner.Save(aggregate);

    public Task<IEnumerable<Event>> SaveAsync<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate => inner.SaveAsync(aggregate);

    public TResult GetById<TResult>(string correlationId) where TResult : IAggregate, new() => Read(() => inner.GetById<TResult>(correlationId), correlationId);

    public TResult GetById<TResult>(string correlationId, int eventsToLoad) where TResult : IAggregate, new() =>
        Read(() => inner.GetById<TResult>(correlationId, eventsToLoad), correlationId);

    public void DeleteAggregate<TAggregate>(string correlationId, bool hard) => inner.DeleteAggregate<TAggregate>(correlationId, hard);

    private static T Read<T>(Func<T> read, string id)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex.GetBaseException() is StreamDeletedException)
        {
            throw new AggregateNotFoundException($"the stream of {id} was deleted");
        }
    }
}
