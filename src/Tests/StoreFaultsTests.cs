using Adapter;
using Domain.Aggregates;
using Evento;
using Grpc.Core;
using Host;

namespace Tests;

// The store's repository as the host wires it: what KurrentDB throws when it does not answer reaches the consumer as a
// HostFault (the command stays queued), whatever status the call failed with and however Evento's sync calls wrap it.
[TestFixture]
public class StoreFaultsTests
{
    private sealed class Throwing(Exception fault) : IDomainRepository
    {
        public IEnumerable<Event> Save<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate => throw fault;
        public Task<IEnumerable<Event>> SaveAsync<TAggregate>(TAggregate aggregate) where TAggregate : IAggregate => throw fault;
        public TResult GetById<TResult>(string correlationId) where TResult : IAggregate, new() => throw fault;
        public TResult GetById<TResult>(string correlationId, int eventsToLoad) where TResult : IAggregate, new() => throw fault;
        public void DeleteAggregate<TAggregate>(string correlationId, bool hard) => throw fault;
    }

    private static Exception Thrown(Exception fault)
    {
        var repository = new StoreFaults(new Throwing(fault));
        return Assert.Catch(() => repository.GetById<Ordering>("5b0c6a7e-1d2f-4e3a-9b8c-7d6e5f4a3b2c"))!;
    }

    [TestCase(StatusCode.Unavailable)]
    [TestCase(StatusCode.DeadlineExceeded)]
    [TestCase(StatusCode.Internal)]
    [TestCase(StatusCode.Cancelled)]
    public void A_call_the_store_did_not_answer_is_a_host_fault_however_it_failed(StatusCode status)
    {
        var thrown = Thrown(new AggregateException(new RpcException(new Status(status, "the store went away"))));
        Assert.That(thrown, Is.TypeOf<StoreUnavailableException>());
        Assert.That(HostFault.Is(thrown), Is.True);
    }

    [Test]
    public void A_timeout_is_a_host_fault() => Assert.That(HostFault.Is(Thrown(new TimeoutException())), Is.True);

    [Test]
    public void A_deleted_stream_is_an_aggregate_not_there_though_KurrentDB_wraps_its_RpcException_in_it()
    {
        var deleted = new KurrentDB.Client.StreamDeletedException("WindletMarket-Ordering-x", new RpcException(new Status(StatusCode.FailedPrecondition, "stream-deleted")));
        var thrown = Thrown(new AggregateException(deleted));
        Assert.That(thrown, Is.TypeOf<AggregateNotFoundException>(), "the clock forgets it: no restart loop on a tombstone");
        Assert.That(HostFault.Is(thrown), Is.False);
    }

    [Test]
    public void A_typed_answer_of_the_store_is_not_a_host_fault_though_it_wraps_an_RpcException()
    {
        var denied = new KurrentDB.Client.AccessDeniedException("denied", new RpcException(new Status(StatusCode.PermissionDenied, "denied")));
        var thrown = Thrown(new AggregateException(denied));
        Assert.That((thrown is StoreUnavailableException, HostFault.Is(thrown)), Is.EqualTo((false, false)), "restarting answers it the same: the message goes to the DLQ");
    }

    [Test]
    public void A_fault_of_the_command_is_not_one()
    {
        var thrown = Thrown(new InvalidOperationException("the aggregate refused"));
        Assert.That((thrown is StoreUnavailableException, HostFault.Is(thrown)), Is.EqualTo((false, false)));
    }
}
