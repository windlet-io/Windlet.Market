using System.Text.Json.Nodes;
using Domain.Events;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An order through the Worker with the in-memory repository: taken, placed, told by its node, stopped, ended, each of the market's
/// own decisions a command of its process manager. Assertions read the EVENTS the repository stored and the behaviour a following
/// command shows.
/// </summary>
public class OrderingTests
{
    private const string Second = "6c1d7b8f-2e3a-4f4b-8c9d-8e7f6a5b4c3d";
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    [Test]
    public void An_order_is_taken_with_its_floors_its_receipt_and_who_placed_it()
    {
        _market.Send("run-job");

        var queued = _market.OrderEvents.Single() as JobQueuedV1;
        Assert.That(queued, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(queued!.TenantId, Is.EqualTo(MarketHarness.Orderer));
            Assert.That((queued.Size, queued.Image, queued.Args), Is.EqualTo(("gpu-24g", "ghcr.io/example/train:1.2", (IList<string>)["--epochs", "3"])));
            Assert.That((queued.MemoryBytes, queued.ComputeApi, queued.ComputeVersion), Is.EqualTo((25769803776L, "cuda", "12.4")));
            Assert.That((queued.PricePerSecond, queued.Currency), Is.EqualTo((0.0004m, "EUR")));
            Assert.That((queued.SenderId, queued.SenderKind), Is.EqualTo(("acct-ada", "agent")));
            Assert.That(queued.QueuedAt, Is.EqualTo(MarketHarness.Start), "the edge's stamp");
            Assert.That(queued.Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer));
        });
    }

    [Test]
    public void An_order_whose_size_has_a_host_memory_floor_is_taken_on_the_second_version_with_it_and_placed_as_any()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["HostMemoryBytes"] = 68719476736L });
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["HostMemoryBytes"] = 68719476736L });

        var queued = _market.OrderEvents.Single() as JobQueuedV2;
        Assert.That(queued, Is.Not.Null, "a redelivery adds nothing");
        Assert.Multiple(() =>
        {
            Assert.That((queued!.TenantId, queued.Size, queued.Image, queued.Args), Is.EqualTo((MarketHarness.Orderer, "gpu-24g", "ghcr.io/example/train:1.2", (IList<string>)["--epochs", "3"])));
            Assert.That((queued.MemoryBytes, queued.ComputeApi, queued.ComputeVersion, queued.HostMemoryBytes), Is.EqualTo((25769803776L, "cuda", "12.4", (long?)68719476736L)));
            Assert.That((queued.DeadlineSeconds, queued.PricePerSecond, queued.Currency, queued.SenderId, queued.SenderKind), Is.EqualTo(((int?)600, 0.0004m, "EUR", "acct-ada", "agent")));
            Assert.That((queued.QueuedAt, queued.Metadata["tenant-id"]), Is.EqualTo((MarketHarness.Start, MarketHarness.Orderer)));
        });

        _market.NodeUp();
        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>().Single().Device, Is.EqualTo("gpu-0"));
        Assert.That(_market.OrderEvents.OfType<JobQueuedV1>(), Is.Empty, "an order with no host floor is queued on the first version, as before");
    }

    [Test]
    public void A_redelivered_order_adds_nothing()
    {
        _market.Send("run-job");
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["Image"] = "another" });
        Assert.That(_market.OrderEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void An_order_is_placed_where_the_process_manager_places_it_on_a_node_of_another_account()
    {
        _market.NodeUp();
        _market.OrderPlaced();

        var placed = _market.OrderEvents.OfType<JobPlacedV1>().Single();
        Assert.That((placed.NodeId, placed.Node, placed.NodeTenantId, placed.Device),
            Is.EqualTo((MarketHarness.NodeId, MarketHarness.NodeName, MarketHarness.Host, "gpu-0")));
        Assert.That(placed.PlacedAt, Is.EqualTo(_market.Now));
        Assert.That(placed.Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer), "the order's stream stays the ordering account's");
    }

    [Test]
    public void An_order_is_placed_once_and_never_by_another_account_or_on_a_node_its_id_does_not_name()
    {
        _market.Send("run-job");
        _market.Send("place-job", new Dictionary<string, dynamic?> { ["NodeId"] = MarketHarness.NodeId, ["TenantId"] = "acct-eve" });
        _market.Send("place-job", new Dictionary<string, dynamic?> { ["NodeId"] = Domain.Services.NodeIds.Of("acct-other", MarketHarness.NodeName) });
        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>(), Is.Empty, "another account's order, and an id that is not lab-a's");

        _market.Place();
        _market.Place(device: "gpu-1");
        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>().Single().Device, Is.EqualTo("gpu-0"), "a redelivery or a second placement adds nothing");
    }

    [Test]
    public void A_placement_of_an_unknown_or_ended_order_records_nothing()
    {
        _market.Place();
        Assert.That(_market.Store.EventStore, Is.Empty);

        _market.Send("run-job");
        _market.Send("stop-job");
        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>(), Is.Empty, "an ended order is never placed");
    }

    [Test]
    public void An_order_no_node_took_fails_with_its_reason_but_not_once_placed()
    {
        _market.Send("run-job");
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost" });
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>(), Is.Empty, "not placed: no node of its was lost");

        _market.Send("fail-job");
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Is.EqualTo("no node could take it before its deadline"));

        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Place(Second);
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        Assert.That(_market.Stream(Second).OfType<JobFailedV1>(), Is.Empty, "a node took it");
    }

    [Test]
    public void An_order_on_a_lost_node_fails_once_with_its_reason()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost" });
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost" });
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost", ["TenantId"] = "acct-eve" });
        var failed = _market.OrderEvents.OfType<JobFailedV1>().Single();
        Assert.That(failed.Reason, Is.EqualTo("the node that ran it was lost"));
        Assert.That((failed.Metadata["$correlationId"], failed.Metadata["tenant-id"]), Is.EqualTo((MarketHarness.OrderId, MarketHarness.Orderer)));
    }

    [Test]
    public void The_nodes_facts_are_recorded_verbatim_with_its_name_as_peer_once_each()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Fact("ImagePulling", "f-1");
        _market.Fact("JobStarted", "f-2");
        _market.Fact("JobStarted", "f-2");

        var facts = _market.OrderEvents.OfType<NodeFactReportedV1>().ToList();
        Assert.That(facts.Select(f => (f.FactType, f.FactId)), Is.EqualTo(new[] { ("ImagePulling", "f-1"), ("JobStarted", "f-2") }), "a fact told again is heard once");
        var told = JsonNode.Parse(facts[1].Fact)!.AsObject();
        Assert.Multiple(() =>
        {
            Assert.That(told["source"]!.GetValue<string>(), Is.EqualTo("best-peer/lab-a"), "verbatim");
            Assert.That(told["data"]!["peer"]!.GetValue<string>(), Is.EqualTo("lab-a"), "the node's name when it gave none");
            Assert.That(facts[1].Metadata["$correlationId"], Is.EqualTo(MarketHarness.OrderId));
            Assert.That(facts[1].Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer), "on the ordering account's stream");
            Assert.That(facts[1].ReportedAt, Is.EqualTo(_market.Now), "the platform's clock");
        });
    }

    [Test]
    public void A_fact_about_an_order_not_placed_on_the_node_or_naming_the_platform_records_nothing()
    {
        _market.NodeUp();
        _market.Send("run-job");
        _market.Fact("JobStarted", "f-early");
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>(), Is.Empty, "not placed yet");

        _market.Place();
        _market.Send("register-node", new Dictionary<string, dynamic?> { ["Name"] = "lab-b", ["KeyHash"] = new string('2', 64) });
        _market.Send("report-facts", new Dictionary<string, dynamic?>
        {
            ["Node"] = "lab-b",
            ["Facts"] = new List<object> { new Dictionary<string, object?> { ["specversion"] = "1.0", ["id"] = "f-b", ["source"] = "best-peer/lab-b", ["type"] = "JobStarted", ["data"] = new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId } } }
        });
        _market.Send("report-facts", new Dictionary<string, dynamic?>
        {
            ["Facts"] = new List<object> { new Dictionary<string, object?> { ["specversion"] = "1.0", ["id"] = "f-p", ["source"] = "io.windlet/market", ["type"] = "JobFinished", ["data"] = new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId } } }
        });
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>(), Is.Empty, "another node's word, and the platform's name");
    }

    [Test]
    public void A_fact_the_edge_took_as_the_key_was_revoked_still_ends_the_nodes_own_order()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Fact("JobStarted", "f-start");
        _market.Send("revoke-node-key");
        _market.Fact("JobFinished", "f-end");
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>().Select(f => f.FactType), Is.EqualTo(new[] { "JobStarted", "JobFinished" }),
            "taken by the edge while its index still showed the key: the node's word on its own order, never sent again");
        _market.Fact("JobFailed", "f-late");
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>().Count(), Is.EqualTo(2), "the order ended on it");
    }

    [Test]
    public void Readings_an_older_edge_still_sends_are_dropped_not_dead_lettered()
    {
        var readings = Helpers.BuildCloudRequest("./PayloadSamples/register-node.json", _market.Now);
        readings.DataSchema = new Uri(Adapter.Worker.RetiredReadingsSchema, UriKind.RelativeOrAbsolute);
        readings.Type = "ReportReadings";
        readings.Data = @"{""TenantId"":""acct-host"",""Node"":""lab-a"",""Driver"":""580.95"",""Devices"":[{""id"":""gpu-0"",""availability"":{""state"":""free""}}]}";
        Assert.DoesNotThrow(() => _market.Worker.Process(readings), "a throw dead-letters it");
        Assert.That(_market.Store.EventStore, Is.Empty, "never an event");
    }

    [Test]
    public void A_fact_after_the_order_ended_records_nothing()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Fact("JobFinished", "f-end");
        _market.Fact("JobFailed", "f-late");
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>().Select(f => f.FactType), Is.EqualTo(new[] { "JobFinished" }));
    }

    [Test]
    public void A_stop_before_placement_ends_the_order_at_once()
    {
        _market.Send("run-job");
        _market.Send("stop-job");
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>().Single().Reason, Is.EqualTo("stopped by its client"));
    }

    [Test]
    public void A_stop_of_a_placed_order_asks_its_node_and_the_nodes_JobStopped_ends_it()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Send("stop-job");
        _market.Send("stop-job");
        Assert.That(_market.OrderEvents.OfType<JobStoppingV1>().Single().Reason, Is.EqualTo("stopped by its client"), "asked once");

        _market.Fact("JobStopped", "f-stop");
        _market.Advance(TimeSpan.FromSeconds(60));
        _market.Send("end-unconfirmed-stop");
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>(), Is.Empty, "the node's own word ended it");
    }

    [Test]
    public void A_stop_that_waited_in_the_queue_is_timed_when_the_market_took_it()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Advance(TimeSpan.FromSeconds(60));
        _market.Worker.Process(Helpers.BuildCloudRequest("./PayloadSamples/stop-job.json", [], _market.Now.AddSeconds(-60)));
        Assert.That(_market.OrderEvents.OfType<JobStoppingV1>().Single().AskedAt, Is.EqualTo(_market.Now), "the edge sent it a minute ago: the grace runs from now");
    }

    [Test]
    public void A_stop_its_node_never_confirms_is_ended_by_the_market_with_why_it_was_asked()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Send("end-unconfirmed-stop");
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>(), Is.Empty, "never asked to stop");

        _market.Send("stop-job");
        _market.Send("end-unconfirmed-stop", new Dictionary<string, dynamic?> { ["TenantId"] = "acct-eve" });
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>(), Is.Empty, "another account's");
        _market.Advance(TimeSpan.FromSeconds(31));
        _market.Send("end-unconfirmed-stop");
        _market.Send("end-unconfirmed-stop");
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>().Single().Reason, Is.EqualTo("stopped by its client; the node did not confirm in time"));
    }

    [Test]
    public void Another_accounts_stop_and_a_stop_of_an_unknown_order_do_nothing()
    {
        _market.Send("run-job");
        _market.Send("stop-job", new Dictionary<string, dynamic?> { ["TenantId"] = "acct-eve" });
        _market.Send("stop-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = "00000000-0000-4000-8000-000000000999" });
        Assert.That(_market.OrderEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void A_job_past_its_deadline_is_asked_to_stop_once_and_only_when_placed()
    {
        _market.Send("run-job");
        _market.Send("stop-overdue-job");
        Assert.That(_market.OrderEvents.OfType<JobStoppingV1>(), Is.Empty, "not placed");

        _market.Place();
        _market.Fact("JobStarted", "f-start");
        _market.Send("stop-overdue-job");
        _market.Send("stop-overdue-job");
        _market.Send("stop-job");
        var stopping = _market.OrderEvents.OfType<JobStoppingV1>().Single();
        Assert.That((stopping.Reason, stopping.AskedAt), Is.EqualTo(("past its deadline_seconds", _market.Now)));
        Assert.That(stopping.Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer));

        _market.Send("end-unconfirmed-stop");
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>().Single().Reason, Is.EqualTo("past its deadline_seconds; the node did not confirm in time"));
    }
}
