using System.Text.Json.Nodes;
using Domain.Events;
using Domain.Services;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// A node through the Worker and the clock with the in-memory repository: registered, re-keyed, revoked, up, lost, its readings
/// recorded when placement would read them differently. Assertions read the EVENTS the repository stored.
/// </summary>
public class HostingTests
{
    private static readonly string NewKey = new('2', 64);
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    [Test]
    public void A_node_is_registered_under_its_account_and_name_with_its_keys_hash()
    {
        _market.Send("register-node");

        var registered = _market.NodeEvents.Single() as NodeRegisteredV1;
        Assert.That(registered, Is.Not.Null);
        Assert.That((registered!.TenantId, registered.Name, registered.KeyHash), Is.EqualTo((MarketHarness.Host, "lab-a", new string('1', 64))));
        Assert.That(MarketHarness.NodeId, Is.EqualTo(NodeIds.Of("acct-host", "lab-a")).And.Not.EqualTo(NodeIds.Of("acct-other", "lab-a")), "a name is one account's");
    }

    [Test]
    public void Registering_the_name_again_replaces_the_key_and_a_redelivery_never_brings_an_old_one_back()
    {
        _market.Send("register-node");
        _market.Send("register-node", new Dictionary<string, dynamic?> { ["KeyHash"] = NewKey });
        _market.Send("register-node");
        Assert.That(_market.NodeEvents.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(NodeRegisteredV1), nameof(NodeKeyReplacedV1) }));
        Assert.That(((NodeKeyReplacedV1)_market.NodeEvents[1]).KeyHash, Is.EqualTo(NewKey));
    }

    [Test]
    public void A_revoked_node_takes_no_order_and_is_not_heard_until_its_name_is_registered_again()
    {
        _market.NodeUp();
        _market.Send("revoke-node-key");
        _market.Send("revoke-node-key");
        Assert.That(_market.NodeEvents.OfType<NodeKeyRevokedV1>().ToList(), Has.Count.EqualTo(1));

        _market.Advance(TimeSpan.FromMinutes(5));
        _market.Send("report-readings");
        _market.OrderPlaced();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>(), Is.Empty, "no key, no order");

        _market.Send("register-node", new Dictionary<string, dynamic?> { ["KeyHash"] = NewKey });
        _market.Send("report-readings");
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>().ToList(), Has.Count.EqualTo(1));
    }

    [Test]
    public void The_first_report_brings_the_node_up_with_its_readings()
    {
        _market.NodeUp();
        Assert.That(_market.NodeEvents.Skip(1).Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(NodeStateChangedV1), nameof(NodeReadingsReportedV1) }));
        Assert.That(((NodeStateChangedV1)_market.NodeEvents[1]).State, Is.EqualTo("up"));
        var devices = JsonNode.Parse(((NodeReadingsReportedV1)_market.NodeEvents[2]).Devices)!.AsArray();
        Assert.That(devices[0]!["name"]!.GetValue<string>(), Is.EqualTo("RTX 4090"), "verbatim");
    }

    [Test]
    public void Readings_that_change_nothing_placement_reads_are_recorded_at_most_once_a_bound()
    {
        _market.NodeUp();
        var warmer = new JsonArray(OrderingTests.Device("gpu-0", 25769803776, "12.6", "free"));
        warmer[0]!["temperature_c"] = 70;
        _market.Advance(TimeSpan.FromSeconds(5));
        _market.Send("report-readings", new Dictionary<string, dynamic?> { ["Devices"] = warmer });
        _market.Advance(TimeSpan.FromSeconds(5));
        _market.Send("report-readings", new Dictionary<string, dynamic?> { ["Devices"] = warmer });
        Assert.That(_market.NodeEvents.OfType<NodeReadingsReportedV1>().ToList(), Has.Count.EqualTo(1), "a warmer card is not news");

        warmer[0]!["availability"] = new JsonObject { ["state"] = "busy" };
        _market.Send("report-readings", new Dictionary<string, dynamic?> { ["Devices"] = warmer });
        Assert.That(_market.NodeEvents.OfType<NodeReadingsReportedV1>().ToList(), Has.Count.EqualTo(2), "busy is");

        _market.Advance(TimeSpan.FromSeconds(60));
        _market.Send("report-readings", new Dictionary<string, dynamic?> { ["Devices"] = warmer });
        Assert.That(_market.NodeEvents.OfType<NodeReadingsReportedV1>().ToList(), Has.Count.EqualTo(3), "and once a bound regardless");
    }

    [Test]
    public void A_node_silent_past_the_bound_is_lost_and_the_order_it_ran_fails()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Advance(TimeSpan.FromSeconds(90));
        _market.Tick();
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Select(e => e.State), Is.EqualTo(new[] { "up" }), "at the bound, not past it");

        _market.Advance(TimeSpan.FromSeconds(1));
        _market.Tick();
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Select(e => e.State), Is.EqualTo(new[] { "up", "lost" }));
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Is.EqualTo("the node that ran it was lost"));
        Assert.That(_market.NodeEvents.Last().Metadata["tenant-id"], Is.EqualTo(MarketHarness.Host));
    }

    [Test]
    public void An_order_still_live_on_a_node_already_lost_fails_on_the_next_tick()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        var hosting = _market.Store.GetById<Domain.Aggregates.Hosting>(MarketHarness.NodeId);
        hosting.MarkLost(_market.Now);
        new Adapter.ObservedRepository(_market.Store, _market.View).Save(hosting);
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>(), Is.Empty, "the node was saved lost, its order not yet: a store hiccup, a restart");

        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Is.EqualTo("the node that ran it was lost"));
    }

    [Test]
    public void A_node_whose_stream_was_deleted_leaves_the_view_once_the_clock_would_decide_on_it_and_its_order_still_fails()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Store.DeleteAggregate<Domain.Aggregates.Hosting>(MarketHarness.NodeId, hard: true);
        _market.Advance(TimeSpan.FromSeconds(91));
        Assert.DoesNotThrow(() => _market.Tick());
        Assert.That(_market.View.Node(MarketHarness.NodeId), Is.Null, "nothing left in the store to decide on");
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Is.EqualTo("the node that ran it was lost"));

        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = "6c1d7b8f-2e3a-4f4b-8c9d-8e7f6a5b4c3d" });
        _market.Tick();
        Assert.That(_market.Stream("6c1d7b8f-2e3a-4f4b-8c9d-8e7f6a5b4c3d").OfType<JobPlacedV1>(), Is.Empty, "never placed on a node that is gone");
    }

    [Test]
    public void An_order_whose_stream_was_deleted_leaves_the_view_when_its_node_is_lost()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Store.DeleteAggregate<Domain.Aggregates.Ordering>(MarketHarness.OrderId, hard: true);
        _market.Advance(TimeSpan.FromSeconds(91));
        Assert.DoesNotThrow(() => _market.Tick());
        Assert.That(_market.View.Order(MarketHarness.OrderId), Is.Null);
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Select(e => e.State), Is.EqualTo(new[] { "up", "lost" }), "the node is still lost");
    }

    [Test]
    public void A_fact_counts_as_hearing_the_node_and_a_report_after_it_was_lost_brings_it_back_up()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Advance(TimeSpan.FromSeconds(80));
        _market.Fact("JobStarted", "f-1");
        _market.Advance(TimeSpan.FromSeconds(80));
        _market.Tick();
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Count(e => e.State == "lost"), Is.Zero, "heard 80 s ago");

        _market.Advance(TimeSpan.FromSeconds(11));
        _market.Tick();
        _market.Send("report-readings");
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Select(e => e.State), Is.EqualTo(new[] { "up", "lost", "up" }));
    }

    [Test]
    public void After_a_restart_every_node_counts_as_heard_at_the_start()
    {
        _market.NodeUp();
        var view = new Adapter.MarketView();
        foreach (var evt in _market.NodeEvents) view.Apply(MarketHarness.NodeId, evt);
        var fresh = new Adapter.MarketClock(new Adapter.ObservedRepository(_market.Store, view), view, _market.Options, MarketHarness.Start.AddHours(1), Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

        fresh.Tick(MarketHarness.Start.AddHours(1).AddSeconds(90));
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Count(e => e.State == "lost"), Is.Zero, "the bound runs from the restart");
        fresh.Tick(MarketHarness.Start.AddHours(1).AddSeconds(91));
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Count(e => e.State == "lost"), Is.EqualTo(1));
    }

    [Test]
    public void A_report_or_a_revoke_for_a_node_never_registered_records_nothing()
    {
        _market.Send("report-readings");
        _market.Send("revoke-node-key");
        _market.Fact("JobStarted", "f-x");
        Assert.That(_market.Store.EventStore, Is.Empty);
    }
}
