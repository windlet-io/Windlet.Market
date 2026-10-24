using System.Text.Json.Nodes;
using Domain.Events;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An order through the Worker and the clock with the in-memory repository: taken, placed, told by its node, stopped, ended.
/// Assertions read the EVENTS the repository stored and the behaviour a following command shows.
/// </summary>
public class OrderingTests
{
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
    public void A_redelivered_order_adds_nothing()
    {
        _market.Send("run-job");
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["Image"] = "another" });
        Assert.That(_market.OrderEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void The_clock_places_an_order_on_a_free_device_that_meets_its_floors_on_a_node_of_another_account()
    {
        _market.NodeUp();
        _market.OrderPlaced();

        var placed = _market.OrderEvents.OfType<JobPlacedV1>().Single();
        Assert.That((placed.NodeId, placed.Node, placed.NodeTenantId, placed.Device),
            Is.EqualTo((MarketHarness.NodeId, MarketHarness.NodeName, MarketHarness.Host, "gpu-0")));
        Assert.That(placed.Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer), "the order's stream stays the ordering account's");
    }

    [Test]
    public void A_device_runs_one_order_at_a_time_and_the_next_waits_for_it()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        const string second = "6c1d7b8f-2e3a-4f4b-8c9d-8e7f6a5b4c3d";
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = second });
        _market.Tick();
        Assert.That(_market.Stream(second).OfType<JobPlacedV1>(), Is.Empty, "gpu-0 runs the first");

        _market.Fact("JobFinished", "f-end", new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId, ["exit_code"] = 0 });
        _market.Tick();
        Assert.That(_market.Stream(second).OfType<JobPlacedV1>().Single().Device, Is.EqualTo("gpu-0"), "free again once the first ended");
    }

    [Test]
    public void A_device_that_misses_a_floor_or_is_busy_takes_nothing()
    {
        _market.Send("register-node");
        var small = new JsonArray(Device("gpu-0", 8L << 30, "12.6", "free"), Device("gpu-1", 24L << 30, "11.8", "free"), Device("gpu-2", 24L << 30, "12.6", "busy"));
        _market.Send("report-readings", new Dictionary<string, dynamic?> { ["Devices"] = small });
        _market.OrderPlaced();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>(), Is.Empty, "too small, CUDA too old, busy");
    }

    [Test]
    public void With_no_node_an_order_waits_for_its_deadline_and_then_fails_with_its_reason()
    {
        _market.Send("run-job");
        _market.Advance(TimeSpan.FromSeconds(599));
        _market.Tick();
        Assert.That(_market.OrderEvents, Has.Count.EqualTo(1), "it waits: nothing pretends to run it");

        _market.Advance(TimeSpan.FromSeconds(1));
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Is.EqualTo("no node could take it before its deadline"));
    }

    [Test]
    public void An_order_that_names_no_deadline_waits_the_markets_queue_bound()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DeadlineSeconds"] = null });
        _market.Advance(_market.Options.QueueWait - TimeSpan.FromSeconds(1));
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>(), Is.Empty);
        _market.Advance(TimeSpan.FromSeconds(1));
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().ToList(), Has.Count.EqualTo(1));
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

        _market.Tick();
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
        _market.NodeUp();
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>(), Is.Empty, "an ended order is never placed");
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
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>(), Is.Empty, "the node's own word ended it");
    }

    [Test]
    public void A_stop_that_waited_in_the_queue_gives_the_node_its_whole_grace_from_when_the_market_took_it()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Advance(TimeSpan.FromSeconds(60));
        _market.Worker.Process(Helpers.BuildCloudRequest("./PayloadSamples/stop-job.json", [], _market.Now.AddSeconds(-60)));
        Assert.That(_market.OrderEvents.OfType<JobStoppingV1>().Single().AskedAt, Is.EqualTo(_market.Now), "the edge sent it a minute ago");

        _market.Send("report-readings");
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>(), Is.Empty, "the node has not had its grace yet");
    }

    [Test]
    public void A_stop_its_node_never_confirms_is_ended_by_the_market_after_the_grace()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Send("stop-job");
        _market.Advance(TimeSpan.FromSeconds(30));
        _market.Send("report-readings");
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>(), Is.Empty, "within the grace");
        _market.Advance(TimeSpan.FromSeconds(1));
        _market.Tick();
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
    public void A_job_running_past_its_deadline_is_asked_to_stop()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Fact("JobStarted", "f-start");
        _market.Advance(TimeSpan.FromSeconds(600));
        _market.Send("report-readings");
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobStoppingV1>(), Is.Empty, "at its deadline, not past it");
        _market.Advance(TimeSpan.FromSeconds(1));
        _market.Send("report-readings");
        _market.Tick();
        Assert.That(_market.OrderEvents.OfType<JobStoppingV1>().Single().Reason, Is.EqualTo("past its deadline_seconds"));
    }

    internal static JsonObject Device(string id, long totalBytes, string cuda, string availability) => new()
    {
        ["id"] = id, ["name"] = "card", ["memory"] = new JsonObject { ["total_bytes"] = totalBytes, ["free_bytes"] = totalBytes },
        ["compute"] = new JsonArray(new JsonObject { ["api"] = "cuda", ["version"] = cuda }), ["availability"] = new JsonObject { ["state"] = availability }
    };
}
