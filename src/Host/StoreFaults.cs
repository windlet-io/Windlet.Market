using Adapter;
using Evento;
using Grpc.Core;
using KurrentDB.Client;

namespace Host;

/// <summary>
/// The store's repository with KurrentDB's own exceptions read as the market's: a deleted stream as an aggregate that is not
/// there (the market treats a tombstoned stream as one that never was), and a store that does not answer as
/// <see cref="StoreUnavailableException"/>, so the consumer leaves the command queued instead of dead-lettering it.
/// </summary>
public sealed class StoreFaults(IDomainRepository inner) : IDomainRepository
{
    public IEnumerable<Event> Save<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate => Call(() => inner.Save(aggregate), aggregate.AggregateId);

    public Task<IEnumerable<Event>> SaveAsync<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate => Call(() => inner.SaveAsync(aggregate), aggregate.AggregateId);

    public TResult GetById<TResult>(string correlationId) where TResult : IAggregate, new() => Call(() => inner.GetById<TResult>(correlationId), correlationId);

    public TResult GetById<TResult>(string correlationId, int eventsToLoad) where TResult : IAggregate, new() =>
        Call(() => inner.GetById<TResult>(correlationId, eventsToLoad), correlationId);

    public void DeleteAggregate<TAggregate>(string correlationId, bool hard) => inner.DeleteAggregate<TAggregate>(correlationId, hard);

    private static T Call<T>(Func<T> call, string id)
    {
        try
        {
            return call();
        }
        catch (Exception ex) when (Find<StreamDeletedException>(ex))
        {
            throw new AggregateNotFoundException($"the stream of {id} was deleted");
        }
        catch (Exception ex) when (Unanswered(ex))
        {
            throw new StoreUnavailableException($"the store did not answer for {id}", ex);
        }
    }

    /// <summary>
    /// KurrentDB unreachable, without a leader, past its deadline, or any gRPC failure of the call (a restart mid-call surfaces as
    /// Internal or Cancelled), anywhere in what was thrown. KurrentDB answers about the stream or the append with a typed exception
    /// that wraps its RpcException (deleted, not found, wrong version, too large, denied): that is an answer, and the search stops.
    /// </summary>
    public static bool Unanswered(Exception? exception)
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
        {
            if (ex is StreamDeletedException or StreamNotFoundException or WrongExpectedVersionException
                or MaximumAppendSizeExceededException or AccessDeniedException) return false;
            if (ex is DiscoveryException or NotLeaderException or TimeoutException) return true;
            if (ex is RpcException) return true;
            if (ex is AggregateException aggregate && aggregate.InnerExceptions.Any(Unanswered)) return true;
        }
        return false;
    }

    private static bool Find<T>(Exception? exception) where T : Exception
    {
        for (var ex = exception; ex is not null; ex = ex.InnerException)
        {
            if (ex is T) return true;
            if (ex is AggregateException aggregate && aggregate.InnerExceptions.Any(Find<T>)) return true;
        }
        return false;
    }
}
