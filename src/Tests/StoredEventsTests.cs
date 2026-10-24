using System.Text.Json;
using Adapter;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// The clock's view after a restart is the view the store holds: every event, written as the store keeps it (its class name, its
/// PascalCase data) and read back in order, rebuilds the same orders and nodes the live view folded.
/// </summary>
public class StoredEventsTests
{
    [Test]
    public void A_view_rebuilt_from_the_stored_events_is_the_live_one()
    {
        var market = new MarketHarness();
        market.NodeUp();
        market.OrderPlaced();
        market.Fact("JobStarted", "f-1");
        market.Send("revoke-node-key");

        var rebuilt = new MarketView();
        foreach (var (id, stream) in market.Store.EventStore)
            foreach (var evt in stream)
                rebuilt.Apply(id, StoredEvents.Decode(evt.GetType().Name, JsonSerializer.Serialize(evt, evt.GetType()))!);

        var order = rebuilt.Order(MarketHarness.OrderId)!;
        var live = market.View.Order(MarketHarness.OrderId)!;
        Assert.Multiple(() =>
        {
            Assert.That((order.TenantId, order.MemoryBytes, order.ComputeApi, order.ComputeVersion, order.DeadlineSeconds, order.QueuedAt),
                Is.EqualTo((live.TenantId, live.MemoryBytes, live.ComputeApi, live.ComputeVersion, live.DeadlineSeconds, live.QueuedAt)));
            Assert.That((order.Phase, order.NodeId, order.Device, order.StartedAt), Is.EqualTo(("running", MarketHarness.NodeId, "gpu-0", (DateTime?)market.Now)));
            var node = rebuilt.Node(MarketHarness.NodeId)!;
            Assert.That((node.TenantId, node.Name, node.State, node.HoldsKey), Is.EqualTo((MarketHarness.Host, "lab-a", "up", false)));
            Assert.That(node.Devices.ToJsonString(), Is.EqualTo(market.View.Node(MarketHarness.NodeId)!.Devices.ToJsonString()));
        });
    }

    [Test]
    public void A_market_stream_names_its_aggregate_and_any_other_stream_or_type_is_not_the_markets()
    {
        Assert.Multiple(() =>
        {
            Assert.That(StoredEvents.AggregateIdOf($"WindletMarket-Ordering-{MarketHarness.OrderId}", "WindletMarket"), Is.EqualTo(MarketHarness.OrderId));
            Assert.That(StoredEvents.AggregateIdOf("WindletAccounting-ManagingAccount-acct-ada", "WindletMarket"), Is.Null);
            Assert.That(StoredEvents.AggregateIdOf("WindletMarketing-Ordering-x", "WindletMarket"), Is.Null);
            Assert.That(StoredEvents.Decode("IndividualOnboardedV1", "{}"), Is.Null);
        });
    }
}
