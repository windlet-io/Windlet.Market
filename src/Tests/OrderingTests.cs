using System.Text.Json.Nodes;
using Domain.Events;
using Domain.Services;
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

        var queued = _market.OrderEvents.Single() as JobQueuedV9;
        Assert.That(queued, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(queued!.TenantId, Is.EqualTo(MarketHarness.Orderer));
            Assert.That((queued.Asked, queued.Image, queued.Args), Is.EqualTo((MarketHarness.Offer, "ghcr.io/example/train:1.2", (IList<string>)["--epochs", "3"])));
            Assert.That((queued.MemoryBytes, queued.ComputeApi, queued.ComputeVersion), Is.EqualTo((25769803776L, "cuda", "12.4")));
            Assert.That((queued.Accepted.Single().PricePerSecond, queued.Currency), Is.EqualTo((0.0004m, "EUR")));
            Assert.That((queued.SenderId, queued.SenderKind), Is.EqualTo(("acct-ada", "agent")));
            Assert.That(queued.QueuedAt, Is.EqualTo(MarketHarness.Start), "the edge's stamp");
            Assert.That(queued.Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer));
        });
    }

    [Test]
    public void An_order_with_a_host_memory_floor_is_taken_with_it_and_placed_as_any()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["HostMemoryBytes"] = 68719476736L });
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["HostMemoryBytes"] = 68719476736L });

        var queued = _market.OrderEvents.Single() as JobQueuedV9;
        Assert.That(queued, Is.Not.Null, "a redelivery adds nothing");
        Assert.Multiple(() =>
        {
            Assert.That((queued!.TenantId, queued.Asked, queued.Image, queued.Args), Is.EqualTo((MarketHarness.Orderer, MarketHarness.Offer, "ghcr.io/example/train:1.2", (IList<string>)["--epochs", "3"])));
            Assert.That((queued.MemoryBytes, queued.ComputeApi, queued.ComputeVersion, queued.HostMemoryBytes), Is.EqualTo((25769803776L, "cuda", "12.4", (long?)68719476736L)));
            Assert.That((queued.DeadlineSeconds, queued.Currency, queued.SenderId, queued.SenderKind), Is.EqualTo(((int?)600, "EUR", "acct-ada", "agent")));
            Assert.That((queued.QueuedAt, queued.Metadata["tenant-id"]), Is.EqualTo((MarketHarness.Start, MarketHarness.Orderer)));
        });

        _market.NodeUp();
        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Single().Device, Is.EqualTo("gpu-0"));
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

        var placed = _market.OrderEvents.OfType<JobPlacedV3>().Single();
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
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>(), Is.Empty, "another account's order, and an id that is not lab-a's");

        _market.Place();
        _market.Place(device: "gpu-1");
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Single().Device, Is.EqualTo("gpu-0"), "a redelivery or a second placement adds nothing");
    }

    [Test]
    public void A_placement_of_an_unknown_or_ended_order_records_nothing()
    {
        _market.Place();
        Assert.That(_market.Store.EventStore, Is.Empty);

        _market.Send("run-job");
        _market.Send("stop-job");
        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>(), Is.Empty, "an ended order is never placed");
    }

    [Test]
    public void An_order_no_node_took_fails_with_its_reason_but_not_once_placed()
    {
        _market.Send("run-job");
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost" });
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>(), Is.Empty, "not placed: no node of its was lost");

        _market.Send("fail-job");
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Is.EqualTo("no node could take it within the platform's queue wait"));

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
        _market.Fact("JobStarted", "f-start");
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
            Assert.That(told["source"]!.GetValue<string>(), Is.EqualTo("windlet-node/lab-a"), "verbatim");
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
            ["Facts"] = new List<object> { new Dictionary<string, object?> { ["specversion"] = "1.0", ["id"] = "f-b", ["source"] = "windlet-node/lab-b", ["type"] = "JobStarted", ["data"] = new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId } } }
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

    private void Started()
    {
        _market.NodeUp();
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L });
        _market.Place();
        _market.Fact("JobStarted", "f-start");
    }

    private void Ended(string type = "JobFinished") => _market.Fact(type, "f-end");

    [Test]
    public void Inputs_read_from_the_accounts_own_store_are_resolved_with_it()
    {
        const string store = "azure-blob:https://teamacct.blob.core.windows.net/runs/windlet";
        _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 107374182400L,
            ["Inputs"] = new List<string> { "store:data/train.csv", "data/a.csv" },
            ["ResolvedInputs"] = new List<object>
            {
                new Dictionary<string, object> { ["Key"] = "data/train.csv", ["Bytes"] = 0L, ["Store"] = store },
                new Dictionary<string, object> { ["Key"] = "data/a.csv", ["Bytes"] = 10L }
            }
        });
        Assert.That(_market.OrderEvents.OfType<InputsResolvedV2>().Single().Inputs, Is.EqualTo(new[] { new ResolvedInputV2("data/train.csv", 0, store), new ResolvedInputV2("data/a.csv", 10, null) }));
        Assert.That(_market.OrderEvents.OfType<InputsResolvedV1>(), Is.Empty);
    }

    [TestCase("http://teamacct.blob.core.windows.net/runs")]
    [TestCase("ftp:https://teamacct.example/runs")]
    [TestCase("s3:https://user@team.example/runs")]
    public void An_input_in_a_store_of_another_kind_is_refused_by_name_and_is_no_order(string store)
    {
        var refused = Assert.Throws<ArgumentException>(() => _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 107374182400L,
            ["Inputs"] = new List<string> { "store:data/train.csv" },
            ["ResolvedInputs"] = new List<object> { new Dictionary<string, object> { ["Key"] = "data/train.csv", ["Bytes"] = 0L, ["Store"] = store } }
        }));
        Assert.That(refused!.Message, Does.Contain("Store"));
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void An_order_with_a_disk_and_inputs_is_taken_with_them_its_inputs_resolved_once_and_it_is_placed_with_its_disk()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 107374182400L,
            ["Inputs"] = new List<string> { "data/", "orders/6c1d7b8f-2e3a-4f4b-8c9d-8e7f6a5b4c3d/" },
            ["ResolvedInputs"] = new List<object> { new Dictionary<string, object> { ["Key"] = "data/a.csv", ["Bytes"] = 10L } }
        });
        _market.NodeUp();
        _market.Place();

        var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
        Assert.That((queued.DiskBytes, queued.Inputs), Is.EqualTo(((long?)107374182400L, (IList<string>)["data/", "orders/6c1d7b8f-2e3a-4f4b-8c9d-8e7f6a5b4c3d/"])));
        Assert.That(_market.OrderEvents.OfType<InputsResolvedV1>().Single().Inputs, Is.EqualTo(new[] { new ResolvedInput("data/a.csv", 10) }));
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Single().DiskBytes, Is.EqualTo(107374182400L));
    }

    [Test]
    public void An_order_with_its_images_size_is_taken_with_it_and_placed_with_its_disk()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 107374182400L,
            ["ImageBytes"] = 9_050_000_000L,
            ["Inputs"] = new List<string> { "data/" },
            ["ResolvedInputs"] = new List<object> { new Dictionary<string, object> { ["Key"] = "data/a.csv", ["Bytes"] = 10L } }
        });
        _market.NodeUp();
        _market.Place();

        var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
        Assert.That((queued.DiskBytes, queued.ImageBytes, queued.Inputs), Is.EqualTo(((long?)107374182400L, (long?)9_050_000_000L, (IList<string>)["data/"])));
        Assert.That(_market.OrderEvents.OfType<InputsResolvedV1>().Single().Inputs, Is.EqualTo(new[] { new ResolvedInput("data/a.csv", 10) }));
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Single().DiskBytes, Is.EqualTo(107374182400L), "placed with its disk");
    }

    [Test]
    public void An_image_size_under_one_byte_takes_no_order()
    {
        foreach (var bytes in new[] { 0L, -1L })
            Assert.That(Assert.Throws<ArgumentException>(() => _market.Send("run-job", new Dictionary<string, dynamic?> { ["ImageBytes"] = bytes }))!.Message,
                Does.Contain("ImageBytes"), "the schema refuses it by name");
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void An_order_with_a_network_is_taken_with_its_sites_and_placed_with_its_disk()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 107374182400L,
            ["Network"] = "sites",
            ["Sites"] = new List<string> { "pypi.org", "huggingface.co" },
            ["Inputs"] = new List<string> { "data/" },
            ["ResolvedInputs"] = new List<object> { new Dictionary<string, object> { ["Key"] = "data/a.csv", ["Bytes"] = 10L } }
        });
        _market.NodeUp();
        _market.Place();

        var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
        Assert.That((queued.Network, queued.Sites, queued.DiskBytes, queued.ImageBytes), Is.EqualTo(("sites", (IList<string>?)["pypi.org", "huggingface.co"], (long?)107374182400L, (long?)null)));
        Assert.That(_market.OrderEvents.OfType<InputsResolvedV1>().Single().Inputs, Is.EqualTo(new[] { new ResolvedInput("data/a.csv", 10) }));
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Single().DiskBytes, Is.EqualTo(107374182400L));
    }

    [Test]
    public void An_order_with_a_network_keeps_its_images_size()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 1000L, ["ImageBytes"] = 500L, ["Network"] = "sites", ["Sites"] = new List<string> { "pypi.org" }
        });
        Assert.That(_market.OrderEvents.OfType<JobQueuedV9>().Single().ImageBytes, Is.EqualTo(500L));
    }

    [Test]
    public void An_order_that_asks_for_no_network_keeps_no_sites()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1000L, ["Sites"] = new List<string> { "pypi.org" } });
        var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
        Assert.That((queued.Network, queued.Sites), Is.EqualTo(((string?)null, (IList<string>?)null)));
    }

    [TestCase("open")]
    [TestCase("none")]
    public void A_network_it_does_not_know_is_refused_by_name_and_is_no_order(string network)
    {
        var refused = Assert.Throws<ArgumentException>(() => _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 1000L, ["Network"] = network, ["Sites"] = new List<string> { "pypi.org" }
        }));
        Assert.That(refused!.Message, Does.Contain("Network"));
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [TestCase(null, true, "DiskBytes")]
    [TestCase(1000L, false, "Sites")]
    public void A_network_with_no_disk_or_sites_is_refused_by_name_and_is_no_order(long? disk, bool withSites, string field)
    {
        var refused = Assert.Throws<ArgumentException>(() => _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = disk, ["Network"] = "sites", ["Sites"] = withSites ? new List<string> { "pypi.org" } : null
        }));
        Assert.That(refused!.Message, Does.Contain(field));
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void A_network_with_an_empty_list_of_sites_is_refused_and_is_no_order()
    {
        Assert.Throws<ArgumentException>(() => _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 1000L, ["Network"] = "sites", ["Sites"] = new List<string>()
        }));
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void An_order_with_a_port_is_taken_with_its_endpoint_and_no_network()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 1000L, ["Port"] = 8080, ["Endpoint"] = "https://order.run.synion.io", ["Sites"] = new List<string> { "pypi.org" }
        });
        var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
        Assert.That((queued.Port, queued.Endpoint, queued.Network, queued.Sites, queued.DiskBytes), Is.EqualTo(((int?)8080, "https://order.run.synion.io", (string?)null, (IList<string>?)null, (long?)1000L)));
    }

    [Test]
    public void An_order_with_a_port_and_a_network_keeps_both_with_its_sites_and_inputs()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 1000L, ["ImageBytes"] = 500L, ["Port"] = 11434, ["Endpoint"] = "https://order.run.synion.io", ["Network"] = "sites", ["Sites"] = new List<string> { "registry.ollama.ai" },
            ["Inputs"] = new List<string> { "data/" },
            ["ResolvedInputs"] = new List<object> { new Dictionary<string, object> { ["Key"] = "data/a.csv", ["Bytes"] = 10L } }
        });
        var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
        Assert.That((queued.Port, queued.Network, queued.Sites, queued.ImageBytes), Is.EqualTo(((int?)11434, "sites", (IList<string>?)["registry.ollama.ai"], (long?)500L)));
        Assert.That(_market.OrderEvents.OfType<InputsResolvedV1>().Count(), Is.EqualTo(1));
    }

    [TestCase(1000L, 8080, null)]
    [TestCase(null, 8080, "https://order.run.synion.io")]
    public void A_port_with_no_disk_or_no_endpoint_is_refused_naming_it_and_is_no_order(long? disk, int port, string? endpoint)
    {
        var refused = Assert.Throws<ArgumentException>(() => _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = disk, ["Port"] = port, ["Endpoint"] = endpoint }));
        Assert.That(refused!.Message, Does.Contain(disk is null ? "DiskBytes" : "Endpoint"));
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [TestCase(1023)]
    [TestCase(65536)]
    [TestCase(0)]
    public void A_port_outside_what_an_unprivileged_job_binds_is_refused_and_is_no_order(int port)
    {
        Assert.Throws<ArgumentException>(() => _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 1000L, ["Port"] = port, ["Endpoint"] = "https://order.run.synion.io"
        }));
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void Listening_is_one_fact_told_once_after_the_job_started_and_never_a_nodes_plain_fact()
    {
        _market.NodeUp();
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1000L, ["Port"] = 8080, ["Endpoint"] = "https://order.run.synion.io" });
        _market.Place();
        _market.Fact("JobListening", "f-early");
        Assert.That(_market.OrderEvents.OfType<JobListeningV1>(), Is.Empty, "not started");

        _market.Fact("JobStarted", "f-start");
        _market.Fact("JobListening", "f-listening");
        _market.Fact("JobListening", "f-listening");
        _market.Fact("JobListening", "f-listening-again");

        var listening = _market.OrderEvents.OfType<JobListeningV1>().Single();
        Assert.That((listening.FactId, listening.Port), Is.EqualTo(("f-listening", 8080)));
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>().Select(f => f.FactType), Does.Not.Contain("JobListening"));
    }

    [Test]
    public void An_order_with_no_port_never_listens_and_an_ended_one_no_longer_does()
    {
        _market.NodeUp();
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1000L });
        _market.Place();
        _market.Fact("JobStarted", "f-start");
        _market.Fact("JobListening", "f-listening");
        Assert.That(_market.OrderEvents.OfType<JobListeningV1>(), Is.Empty, "no port");

        _market.Fact("JobFinished", "f-end");
        _market.Fact("JobListening", "f-late");
        Assert.That(_market.OrderEvents.OfType<JobListeningV1>(), Is.Empty, "ended");
    }

    [Test]
    public void An_order_with_its_images_size_and_no_disk_is_placed_without_one()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["ImageBytes"] = 1_000_000L });
        _market.NodeUp();
        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobQueuedV9>().Single().DiskBytes, Is.Null);
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Single().DiskBytes, Is.Null);
    }

    [Test]
    public void An_order_with_no_inputs_resolves_none()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L });
        Assert.That(_market.OrderEvents.OfType<InputsResolvedV1>(), Is.Empty);
    }

    [Test]
    public void The_fetch_is_a_fact_only_while_the_order_is_placed_and_not_started()
    {
        _market.NodeUp();
        _market.Send("run-job");
        _market.Fact("InputsFetched", "f-early", new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId, ["objects"] = 2, ["bytes"] = 20, ["seconds"] = 3 });
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>(), Is.Empty, "not placed");

        _market.Place();
        _market.Fact("InputsFetched", "f-fetched", new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId, ["objects"] = 2, ["bytes"] = 20, ["seconds"] = 3 });
        _market.Fact("JobStarted", "f-start");
        _market.Fact("InputsFetched", "f-late", new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId, ["objects"] = 2, ["bytes"] = 20, ["seconds"] = 3 });
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>().Select(f => f.FactId), Is.EqualTo(new[] { "f-fetched", "f-start" }));
    }

    [Test]
    public void A_placed_order_not_started_fails_for_its_fetch_and_a_started_one_does_not()
    {
        _market.NodeUp();
        _market.Send("run-job");
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "inputs-not-fetched" });
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>(), Is.Empty, "not placed");
        _market.Place();
        _market.Fact("JobStarted", "f-start");
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "inputs-not-fetched" });
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>(), Is.Empty, "started");

        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Place(Second);
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second, ["Why"] = "inputs-not-fetched" });
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second, ["Why"] = "inputs-not-fetched" });
        var requeued = _market.Stream(Second).OfType<JobRequeuedV1>().Single();
        Assert.That((requeued.Reason, requeued.Attempt, requeued.NodeId), Is.EqualTo(("its inputs were not fetched within storage.input_seconds", 2, MarketHarness.NodeId)), "the node's failure: queued again");
        Assert.That(_market.Stream(Second).OfType<JobFailedV1>(), Is.Empty);
    }

    [Test]
    public void An_order_its_node_fails_before_the_start_for_the_nodes_reason_is_queued_again_and_placed_on_another_node_only()
    {
        _market.NodeUp();
        NodeUp("lab-b");
        _market.OrderPlaced();
        _market.Fact("ImagePulling", "f-pull");
        FailedByNode("f-fail", "the node that ran it was stopped by its owner");
        FailedByNode("f-fail", "the node that ran it was stopped by its owner");

        var requeued = _market.OrderEvents.OfType<JobRequeuedV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((requeued.NodeId, requeued.FactId, requeued.Reason, requeued.Attempt), Is.EqualTo((MarketHarness.NodeId, "f-fail", "the node that ran it was stopped by its owner", 2)));
            Assert.That(requeued.Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer));
            Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>().Select(f => f.FactType), Is.EqualTo(new[] { "ImagePulling" }), "the node's JobFailed is the requeue, not a fact that ends it");
            Assert.That(_market.OrderEvents.OfType<JobFailedV1>(), Is.Empty);
        });

        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Count(), Is.EqualTo(1), "never on the node that failed it");
        _market.Fact("JobStarted", "f-late");
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>().Count(), Is.EqualTo(1), "that node's word no longer counts");
        PlaceOn("lab-b");
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Last().NodeId, Is.EqualTo(NodeIds.Of(MarketHarness.Host, "lab-b")));
    }

    [TestCase("the node could not make the order's disk")]
    [TestCase("the node has no room for the order's disk")]
    public void An_order_its_node_had_no_disk_for_is_queued_again(string reason)
    {
        _market.NodeUp();
        NodeUp("lab-b");
        _market.OrderPlaced();
        FailedByNode("f-disk", reason);

        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>().Single().Reason, Is.EqualTo(reason));
    }

    [Test]
    public void An_order_placed_to_land_on_a_node_that_no_longer_lands_is_queued_again()
    {
        _market.NodeUp();
        NodeUp("lab-b");
        _market.OrderPlaced();
        FailedByNode("f-fail", "this node does not land an order's results as its placement asked");

        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>().Single().Attempt, Is.EqualTo(2));
    }

    [Test]
    public void An_order_its_nodes_fail_three_times_ends_saying_nothing_was_billed_and_to_order_again()
    {
        _market.NodeUp();
        NodeUp("lab-b");
        NodeUp("lab-c");
        _market.OrderPlaced();
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost" });
        PlaceOn("lab-b");
        FailedByNode("f-b", "its image's pull made no progress within the node's bound, so the node gave it up", "lab-b");
        PlaceOn("lab-c");
        FailedByNode("f-c", "the node has no room for the order's disk", "lab-c");

        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>().Select(r => (r.Attempt, r.Reason)), Is.EqualTo(new[]
        {
            (2, "the node that ran it was lost"), (3, "its image's pull made no progress within the node's bound, so the node gave it up")
        }));
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason,
            Is.EqualTo("the node has no room for the order's disk; it was placed on 3 nodes and none could run it, so nothing was billed: order it again later"));
    }

    [Test]
    public void An_order_whose_last_node_had_no_room_for_its_image_ends_saying_to_order_a_smaller_one()
    {
        _market.NodeUp();
        NodeUp("lab-b");
        NodeUp("lab-c");
        _market.OrderPlaced();
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost" });
        PlaceOn("lab-b");
        FailedByNode("f-b", "the node has no room for its image", "lab-b");
        PlaceOn("lab-c");
        FailedByNode("f-c", "the node has no room for its image", "lab-c");
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Does.Contain("image_most_bytes").And.Not.Contain("order it again later"));
    }

    [Test]
    public void A_failure_on_the_orders_side_after_the_start_or_after_a_stop_ends_it_as_the_node_told()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        FailedByNode("f-image", "its image was not found, or its registry refused it or could not be reached");
        Assert.That(_market.OrderEvents.OfType<NodeFactReportedV1>().Single().FactType, Is.EqualTo("JobFailed"), "the order's own fault: ended");

        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Place(Second);
        _market.Fact("JobStarted", "f-run", new Dictionary<string, object?> { ["job"] = Second });
        FailedByNode("f-gone", "the node that ran it was restarted", order: Second);
        Assert.That(_market.Stream(Second).OfType<JobRequeuedV1>(), Is.Empty, "it had started: not run again");

        const string third = "7d2e8c9f-3f4b-4a5c-9dae-9f8a7b6c5d4e";
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = third });
        _market.Place(third);
        _market.Send("stop-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = third });
        FailedByNode("f-stopped", "the node that ran it was stopped by its owner", order: third);
        Assert.That(_market.Stream(third).OfType<JobRequeuedV1>(), Is.Empty, "its client asked it stopped: not placed again");
    }

    [Test]
    public void A_fail_job_decided_about_the_node_that_failed_it_does_nothing_once_it_is_placed_on_another()
    {
        _market.NodeUp();
        NodeUp("lab-b");
        _market.OrderPlaced();
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost", ["NodeId"] = MarketHarness.NodeId });
        PlaceOn("lab-b");
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost", ["NodeId"] = MarketHarness.NodeId });
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "inputs-not-fetched", ["NodeId"] = MarketHarness.NodeId });
        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>().Count(), Is.EqualTo(1), "a late or repeated decision about lab-a leaves lab-b's placement");
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost", ["NodeId"] = NodeIds.Of(MarketHarness.Host, "lab-b") });
        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>().Last().NodeId, Is.EqualTo(NodeIds.Of(MarketHarness.Host, "lab-b")));
    }

    [Test]
    public void A_requeued_order_no_other_node_takes_ends_saying_nothing_was_billed()
    {
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost" });
        _market.Send("fail-job");
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Is.EqualTo("no other node could take it after its node failed it, so nothing was billed: order it again later"));
    }

    private void NodeUp(string name)
    {
        _market.Send("register-node", new Dictionary<string, dynamic?> { ["Name"] = name });
        _market.Send("mark-node-up", new Dictionary<string, dynamic?> { ["Node"] = name });
    }

    private void PlaceOn(string name) =>
        _market.Send("place-job", new Dictionary<string, dynamic?> { ["NodeId"] = NodeIds.Of(MarketHarness.Host, name), ["Node"] = name, ["Device"] = "gpu-0" });

    private void FailedByNode(string factId, string reason, string node = MarketHarness.NodeName, string order = MarketHarness.OrderId)
    {
        var fact = new Dictionary<string, object?>
        {
            ["specversion"] = "1.0", ["id"] = factId, ["source"] = $"windlet-node/{node}", ["type"] = "JobFailed",
            ["data"] = new Dictionary<string, object?> { ["job"] = order, ["reason"] = reason }
        };
        _market.Send("report-facts", new Dictionary<string, dynamic?> { ["Node"] = node, ["Facts"] = new List<object> { fact } });
    }

    [Test]
    public void An_output_is_stored_once_after_a_run_that_started_and_finished_with_its_listing_bounded()
    {
        Started();
        _market.Send("store-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputsStoredV1>(), Is.Empty, "still running");

        Ended();
        var files = Enumerable.Range(0, 250).Select(i => new Dictionary<string, object> { ["Path"] = $"f{i}", ["Bytes"] = 1L }).Cast<object>().ToList();
        _market.Send("store-job-output", new Dictionary<string, dynamic?> { ["Files"] = files, ["Bytes"] = 250L });
        _market.Send("store-job-output", new Dictionary<string, dynamic?> { ["Bytes"] = 9L });
        _market.Send("fail-job-output");
        _market.Send("store-job-output", new Dictionary<string, dynamic?> { ["TenantId"] = "acct-eve" });

        var stored = _market.OrderEvents.OfType<OutputsStoredV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((stored.Bytes, stored.FileCount, stored.Files.Count, stored.FilesTruncated, stored.Seconds), Is.EqualTo((250L, 250, 100, false, 12)), "the node's own flag, not the cut of this event");
            Assert.That(_market.OrderEvents.OfType<OutputListedV1>().Select(l => (l.From, l.Files.Count)), Is.EqualTo(new[] { (100, 100), (200, 50) }));
            Assert.That(_market.OrderEvents.OfType<OutputFailedV1>(), Is.Empty, "stored already");
        });
    }

    [Test]
    public void An_output_that_names_its_archive_is_stored_with_it_and_where_each_file_begins()
    {
        Started();
        Ended();
        var files = Enumerable.Range(0, 150).Select(i => new Dictionary<string, object> { ["Path"] = $"f{i}", ["Bytes"] = 1L, ["Offset"] = 512L + 1024L * i }).Cast<object>().ToList();
        _market.Send("store-job-output", new Dictionary<string, dynamic?> { ["Files"] = files, ["Bytes"] = 153_600L, ["Archive"] = "output.tar" });

        var stored = _market.OrderEvents.OfType<OutputsStoredV2>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((stored.Archive, stored.FileCount, stored.Files.Count, stored.Files[1]), Is.EqualTo(("output.tar", 150, 100, new ArchivedFile("f1", 1L, 1536L))));
            Assert.That(_market.OrderEvents.OfType<OutputListedV2>().Single().Files[0], Is.EqualTo(new ArchivedFile("f100", 1L, 512L + 1024L * 100)));
            Assert.That(_market.OrderEvents.OfType<OutputsStoredV1>().Concat<Evento.Event>(_market.OrderEvents.OfType<OutputListedV1>()), Is.Empty, "V1 only when the archive is not named");
        });
        _market.Send("fail-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputFailedV1>(), Is.Empty, "stored already");
    }

    [Test]
    public void An_output_the_node_wrote_to_the_accounts_own_store_is_stored_naming_the_store_and_its_hash()
    {
        Started();
        Ended();
        var hash = new string('A', 64);
        _market.Send("store-job-output", new Dictionary<string, dynamic?>
        {
            ["Files"] = new List<object> { new Dictionary<string, object> { ["Path"] = "model.bin", ["Bytes"] = 9L, ["Offset"] = 512L } },
            ["Bytes"] = 2048L, ["Archive"] = "output.tar", ["Store"] = "azure-blob:https://teamacct.blob.core.windows.net/team", ["Sha256"] = hash
        });

        var stored = _market.OrderEvents.OfType<OutputsStoredV3>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((stored.Store, stored.Sha256, stored.Archive, stored.Bytes), Is.EqualTo(("azure-blob:https://teamacct.blob.core.windows.net/team", new string('a', 64), "output.tar", 2048L)));
            Assert.That(stored.Files.Single(), Is.EqualTo(new ArchivedFile("model.bin", 9L, 512L)));
            Assert.That(_market.OrderEvents.OfType<OutputsStoredV2>(), Is.Empty);
        });
        _market.Send("fail-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputFailedV1>(), Is.Empty, "stored already");
    }

    [Test]
    public void A_store_with_no_archive_or_hash_or_not_over_https_is_refused_and_records_nothing()
    {
        Started();
        Ended();
        var file = new List<object> { new Dictionary<string, object> { ["Path"] = "a", ["Bytes"] = 1L, ["Offset"] = 512L } };
        foreach (var (store, archive, sha) in new (string, string?, string?)[]
                 {
                     ("s3:https://s3.example.com/team", null, new string('a', 64)), ("s3:https://s3.example.com/team", "output.tar", null),
                     ("s3:https://s3.example.com/team", "output.tar", "xyz"), ("s3:http://s3.example.com/team", "output.tar", new string('a', 64)),
                     ("https://s3.example.com/team", "output.tar", new string('a', 64)), ("gcs:https://s3.example.com/team", "output.tar", new string('a', 64))
                 })
        {
            var told = new Dictionary<string, dynamic?> { ["Files"] = file, ["Bytes"] = 1024L, ["Store"] = store };
            if (archive is not null) told["Archive"] = archive;
            if (sha is not null) told["Sha256"] = sha;
            Assert.Throws<ArgumentException>(() => _market.Send("store-job-output", told), $"{store} {archive} {sha}");
        }
        Assert.That(_market.OrderEvents.OfType<OutputsStoredV3>().Concat<Evento.Event>(_market.OrderEvents.OfType<OutputsStoredV2>()).Concat(_market.OrderEvents.OfType<OutputsStoredV1>()), Is.Empty);
    }

    [Test]
    public void An_order_that_asks_to_land_its_results_is_taken_saying_so_and_one_that_does_not_says_not()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L, ["Land"] = true });
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second, ["DiskBytes"] = 1024L });

        Assert.Multiple(() =>
        {
            var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
            Assert.That((queued.Land, queued.DiskBytes, queued.Port, queued.Endpoint, queued.Network), Is.EqualTo((true, (long?)1024L, (int?)null, (string?)null, (string?)null)));
            Assert.That(_market.Stream(Second).OfType<JobQueuedV9>().Single().Land, Is.False);
        });
    }

    [Test]
    public void An_order_that_lands_keeps_its_port_its_network_its_sites_and_its_inputs()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?>
        {
            ["DiskBytes"] = 1000L, ["ImageBytes"] = 500L, ["Land"] = true, ["Port"] = 11434, ["Endpoint"] = "https://order.run.synion.io", ["Network"] = "sites", ["Sites"] = new List<string> { "registry.ollama.ai" },
            ["Inputs"] = new List<string> { "data/" },
            ["ResolvedInputs"] = new List<object> { new Dictionary<string, object> { ["Key"] = "data/a.csv", ["Bytes"] = 10L } }
        });
        var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
        Assert.That((queued.Land, queued.Port, queued.Endpoint, queued.Network, queued.Sites, queued.ImageBytes), Is.EqualTo((true, (int?)11434, "https://order.run.synion.io", "sites", (IList<string>?)["registry.ollama.ai"], (long?)500L)));
        Assert.That(_market.OrderEvents.OfType<InputsResolvedV1>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void An_order_by_size_or_with_a_nodes_floors_is_refused_by_its_schema()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => _market.Send("run-job", new Dictionary<string, dynamic?> { ["Size"] = "gpu-24g" }), Throws.ArgumentException, "Windlet.Ui#234");
            Assert.That(() => _market.Send("run-job", new Dictionary<string, dynamic?> { ["DownloadFloorBytesPerSecond"] = 15_000_000L }), Throws.ArgumentException);
            Assert.That(() => _market.Send("run-job", new Dictionary<string, dynamic?> { ["Asked"] = null }), Throws.ArgumentException, "an order names what it accepts");
        });

        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void An_order_that_lands_with_no_disk_is_refused_by_its_schema()
    {
        Assert.That(() => _market.Send("run-job", new Dictionary<string, dynamic?> { ["Land"] = true }), Throws.ArgumentException.With.Message.Contains("DiskBytes"));

        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void A_landed_file_is_one_fact_for_its_name_on_an_order_that_asked_and_stands_after_the_order_ends()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L, ["Land"] = true });
        _market.Place();

        _market.Send("land-job-result");
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Bytes"] = 9L });
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "other.mp4", ["TenantId"] = "acct-eve" });
        _market.Fact("JobFailed", "f-fail", new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId });
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "last.mp4" });

        var landed = _market.OrderEvents.OfType<ResultLandedV1>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(landed.Select(l => l.Name), Is.EqualTo(new[] { "clip-0001.mp4", "last.mp4" }), "a redelivery adds nothing, another account's adds nothing, and a file finishing after the end still lands");
            Assert.That((landed[0].Bytes, landed[0].Sha256), Is.EqualTo((4096L, "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")));
        });
    }

    [Test]
    public void A_file_landed_in_the_accounts_own_store_names_it_and_one_of_another_kind_or_not_over_https_records_nothing()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L, ["Land"] = true });
        _market.Place();

        foreach (var store in new[] { "gcs:https://store.example/runs", "s3:http://store.example/runs", "https://store.example/runs" })
            Assert.Throws<ArgumentException>(() => _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "refused.bin", ["Store"] = store }), store);
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "model.bin", ["Store"] = "azure-blob:https://teamacct.blob.core.windows.net/runs" });
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "model.bin", ["Store"] = "azure-blob:https://teamacct.blob.core.windows.net/runs" });
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "plain.bin" });

        var own = _market.OrderEvents.OfType<ResultLandedV2>().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(own.Select(l => (l.Name, l.Store)), Is.EqualTo(new[] { ("model.bin", "azure-blob:https://teamacct.blob.core.windows.net/runs") }), "once, and only a store of a known kind over https");
            Assert.That(_market.OrderEvents.OfType<ResultLandedV1>().Select(l => l.Name), Is.EqualTo(new[] { "plain.bin" }), "no Store: the platform's storage, as before");
        });
    }

    [Test]
    public void An_order_that_did_not_ask_lands_nothing()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L });

        _market.Send("land-job-result");

        Assert.That(_market.OrderEvents.OfType<ResultLandedV1>(), Is.Empty);
    }

    [Test]
    public void An_output_is_expected_after_a_stop_and_not_after_a_failure_or_a_stop_before_the_start()
    {
        Started();
        Ended("JobStopped");
        _market.Send("fail-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputFailedV1>().Single().Reason, Is.EqualTo("the store refused its output"));
        _market.Send("fail-job-output");
        _market.Send("store-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputFailedV1>().ToList(), Has.Count.EqualTo(1));
        Assert.That(_market.OrderEvents.OfType<OutputsStoredV1>(), Is.Empty);

        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Place(Second);
        _market.Fact("JobFailed", "f-fail", new Dictionary<string, object?> { ["job"] = Second });
        _market.Send("store-job-output", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Send("fail-job-output", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        Assert.That(_market.Stream(Second).OfType<OutputsStoredV1>().Count() + _market.Stream(Second).OfType<OutputFailedV1>().Count(), Is.Zero, "failed after it started");

        const string Third = "7d2e8c9a-3f4b-4a5c-9dae-9f8a7b6c5d4e";
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Third });
        _market.Send("stop-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Third });
        _market.Send("fail-job-output", new Dictionary<string, dynamic?> { ["CorrelationId"] = Third });
        Assert.That(_market.Stream(Third).OfType<OutputFailedV1>(), Is.Empty, "stopped before its start: no output");
    }

    [Test]
    public void An_output_is_expected_after_a_failure_only_when_the_node_says_it_follows()
    {
        Started();
        _market.Fact("JobFailed", "f-end", new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId, ["reason"] = "the container engine says its container failed", ["output_follows"] = true });
        _market.Send("store-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputsStoredV1>().ToList(), Has.Count.EqualTo(1));

        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Place(Second);
        _market.Fact("JobFailed", "f-unstarted", new Dictionary<string, object?> { ["job"] = Second, ["output_follows"] = true });
        _market.Send("store-job-output", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        Assert.That(_market.Stream(Second).OfType<OutputsStoredV1>(), Is.Empty, "it never started: its word changes nothing");
    }

    [Test]
    public void A_fetch_that_says_which_input_failed_queues_the_order_again_with_that_reason()
    {
        const string reason = "its inputs were not fetched: input 2 of 3 (4 bytes): the store no longer has it: check get-storage and order it again with what is there";
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Place(Second);
        _market.Fact("JobFailed", "f-fetch", new Dictionary<string, object?> { ["job"] = Second, ["reason"] = reason });
        var requeued = _market.Stream(Second).OfType<JobRequeuedV1>().Single();
        Assert.That((requeued.Reason, requeued.Attempt), Is.EqualTo((reason, 2)));
    }

    [Test]
    public void An_order_no_node_had_room_for_says_so_at_its_end_and_never_to_order_it_again_later()
    {
        const string noRoom = "the node has no room for its image";
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Place(Second);
        _market.Fact("JobFailed", "f-room", new Dictionary<string, object?> { ["job"] = Second, ["reason"] = noRoom });
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second, ["Why"] = "no-node-in-time" });
        var ended = _market.Stream(Second).OfType<JobFailedV1>().Single();
        Assert.That(ended.Reason, Does.Contain("image_most_bytes").And.Not.Contain("order it again later"));
    }

    [Test]
    public void A_fetch_reason_past_the_bound_never_queues_the_order_again_under_another_reason()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });
        _market.Place(Second);
        _market.Fact("JobFailed", "f-long", new Dictionary<string, object?> { ["job"] = Second, ["reason"] = "its inputs were not fetched: " + new string('x', 400) });
        Assert.That(_market.Stream(Second).OfType<JobRequeuedV1>(), Is.Empty);
    }

    [Test]
    public void A_stop_the_node_never_confirmed_after_the_start_leaves_an_output_pending_for_the_process_manager_to_fail()
    {
        Started();
        _market.Send("stop-job");
        _market.Advance(TimeSpan.FromSeconds(31));
        _market.Send("end-unconfirmed-stop");
        _market.Send("fail-job-output", new Dictionary<string, dynamic?> { ["Reason"] = "its output was not uploaded within storage.output_seconds" });
        Assert.That(_market.OrderEvents.OfType<OutputFailedV1>().Single().Reason, Is.EqualTo("its output was not uploaded within storage.output_seconds"));
    }

    [Test]
    public void A_stored_output_is_forgotten_once_and_only_when_stored()
    {
        Started();
        Ended();
        _market.Send("forget-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputForgottenV1>(), Is.Empty, "pending");
        _market.Send("store-job-output");
        _market.Send("forget-job-output", new Dictionary<string, dynamic?> { ["TenantId"] = "acct-eve" });
        _market.Send("forget-job-output");
        _market.Send("forget-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputForgottenV1>().ToList(), Has.Count.EqualTo(1));
        _market.Send("store-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputsStoredV1>().ToList(), Has.Count.EqualTo(1));
    }

    [Test]
    public void An_outputs_own_keep_is_set_at_the_order_changed_and_given_back_and_ends_with_its_output()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["KeepDays"] = 7, ["DiskBytes"] = 1024L });
        Assert.That(_market.OrderEvents.OfType<OutputKeepSetV1>().Select(e => (e.Days, e.Until)), Is.EqualTo(new[] { ((int?)7, (DateTime?)null) }));
        Started();
        Ended();
        _market.Send("set-job-output-keep", new Dictionary<string, dynamic?> { ["Days"] = null, ["Until"] = "2027-03-01T12:00:00Z" });
        _market.Send("set-job-output-keep", new Dictionary<string, dynamic?> { ["Days"] = null, ["Until"] = "2027-03-01T12:00:00Z" });
        _market.Send("set-job-output-keep", new Dictionary<string, dynamic?> { ["Days"] = 3, ["Until"] = "2027-03-01T12:00:00Z" });
        _market.Send("set-job-output-keep", new Dictionary<string, dynamic?> { ["TenantId"] = "acct-eve" });
        _market.Send("store-job-output");
        _market.Send("set-job-output-keep", new Dictionary<string, dynamic?> { ["Days"] = null });
        Assert.That(_market.OrderEvents.OfType<OutputKeepSetV1>().Select(e => (e.Days, e.Until)),
            Is.EqualTo(new[] { (7, null), ((int?)null, (DateTime?)new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc)), (null, null) }));
        _market.Send("forget-job-output");
        _market.Send("set-job-output-keep");
        Assert.That(_market.OrderEvents.OfType<OutputKeepSetV1>().ToList(), Has.Count.EqualTo(3), "a forgotten output keeps nothing");
    }

    [Test]
    public void An_order_is_named_as_run_job_asks_a_blank_name_records_none_and_a_long_one_is_refused()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["Name"] = "  eval full154 on blog\u0007 " });
        Assert.That(_market.OrderEvents.OfType<OrderNamedV1>().Select(e => e.Name), Is.EqualTo(new[] { "eval full154 on blog" }));
        Assert.That(_market.OrderEvents.IndexOf(_market.OrderEvents.OfType<OrderNamedV1>().Single()), Is.GreaterThan(_market.OrderEvents.IndexOf(_market.OrderEvents.OfType<JobQueuedV9>().Single())));
        foreach (var name in new string?[] { null, "   ", "\u0007" })
        {
            var market = new MarketHarness();
            market.Send("run-job", new Dictionary<string, dynamic?> { ["Name"] = name });
            Assert.That(market.OrderEvents.OfType<JobQueuedV9>().ToList(), Has.Count.EqualTo(1), $"{name?.Length}: the order is taken");
            Assert.That(market.OrderEvents.OfType<OrderNamedV1>(), Is.Empty, $"{name?.Length}: no name");
        }
        var astral = new MarketHarness();
        var emoji = string.Concat(Enumerable.Repeat("\U0001F600", Domain.Aggregates.Ordering.NameMaxLength));
        astral.Send("run-job", new Dictionary<string, dynamic?> { ["Name"] = emoji });
        Assert.That(astral.OrderEvents.OfType<OrderNamedV1>().Single().Name, Is.EqualTo(emoji), "80 characters outside the basic plane are 80, as the schema counts them");
        var refused = new MarketHarness();
        Assert.Throws<ArgumentException>(() => refused.Send("run-job", new Dictionary<string, dynamic?> { ["Name"] = new string('n', Domain.Aggregates.Ordering.NameMaxLength + 1) }));
        Assert.That(refused.OrderEvents, Is.Empty, "the schema refuses a name over the limit");
    }

    [Test]
    public void An_order_held_to_the_node_its_accounts_store_is_on_is_placed_there_and_on_no_other_node()
    {
        var store = "local:lab-b:/srv/team";
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["Node"] = "lab-b", ["Store"] = store });
        var held = _market.OrderEvents.OfType<JobHeldToNodeV1>().Single();
        Assert.That((held.Node, held.Store), Is.EqualTo(("lab-b", store)));
        Assert.That(_market.OrderEvents.IndexOf(held), Is.GreaterThan(_market.OrderEvents.IndexOf(_market.OrderEvents.OfType<JobQueuedV9>().Single())));

        void Place(string account, string node) => _market.Send("place-job", new Dictionary<string, dynamic?>
            { ["NodeId"] = NodeIds.Of(account, node), ["Node"] = node, ["NodeTenantId"] = account, ["Device"] = "gpu-0" });
        Place("acct-ada", "lab-a");
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>(), Is.Empty, "another node of the account is not the store's");
        Place("acct-host", "lab-b");
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>(), Is.Empty, "a node of that name in another account is not the store's");
        Place("acct-ada", "lab-b");
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Single().Node, Is.EqualTo("lab-b"));

        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "model.bin", ["Store"] = store });
        Assert.That(_market.OrderEvents.OfType<ResultLandedV2>(), Is.Empty, "it asked to land nothing");
    }

    [Test]
    public void A_hold_without_its_store_or_naming_another_node_than_the_store_takes_no_order()
    {
        foreach (var (node, store) in new (string?, string?)[] { ("lab-b", null), (null, "local:lab-b:/srv/team"), ("lab-b", "local:lab-c:/srv/team"), ("lab-b", "local:lab-b:/srv/../etc") })
        {
            var market = new MarketHarness();
            market.Send("run-job", new Dictionary<string, dynamic?> { ["Node"] = node, ["Store"] = store });
            Assert.That(market.OrderEvents, Is.Empty, $"{node} {store}");
        }
        var plain = new MarketHarness();
        plain.Send("run-job");
        Assert.That(plain.OrderEvents.OfType<JobHeldToNodeV1>(), Is.Empty, "an order of an account whose store is not on a node is held to none");
    }

    [Test]
    public void A_file_landed_and_an_output_written_in_a_store_on_the_nodes_own_disk_name_it()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L, ["Land"] = true, ["Node"] = "lab-a", ["Store"] = "local:lab-a:/srv/team" });
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "model.bin", ["Store"] = "local:lab-a:/srv/team" });
        Assert.That(_market.OrderEvents.OfType<ResultLandedV2>().Single().Store, Is.EqualTo("local:lab-a:/srv/team"));
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "other.bin", ["Store"] = "local:lab-z:/srv/team" });
        Assert.That(_market.OrderEvents.OfType<ResultLandedV2>().Select(l => l.Name), Is.EqualTo(new[] { "model.bin" }), "another node's disk is not the one the order is held to");
        foreach (var store in new[] { "local:lab-a:srv/team", "local::/srv", "local:Lab-A:/srv" })
            Assert.Throws<ArgumentException>(() => _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "refused.bin", ["Store"] = store }), store);
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "dots.bin", ["Store"] = "local:lab-a:/srv/./team" });
        Assert.That(_market.OrderEvents.OfType<ResultLandedV2>().Select(l => l.Name), Is.EqualTo(new[] { "model.bin" }), "a path with . or .. records nothing");
    }

    [Test]
    public void A_store_on_a_nodes_own_disk_is_taken_only_for_an_order_held_to_that_node()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L, ["Land"] = true });
        _market.Send("land-job-result", new Dictionary<string, dynamic?> { ["Name"] = "model.bin", ["Store"] = "local:lab-a:/srv/team" });
        Assert.That(_market.OrderEvents.OfType<ResultLandedV2>(), Is.Empty, "an order held to no node");

        foreach (var (node, store) in new (string?, string?)[] { (null, null), ("lab-b", "local:lab-b:/srv/team") })
        {
            var market = new MarketHarness();
            var input = new Dictionary<string, object> { ["Key"] = "data/train.txt", ["Bytes"] = 10L, ["Store"] = "local:lab-c:/srv/team" };
            market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L, ["Inputs"] = new List<string> { "store:data/train.txt" }, ["ResolvedInputs"] = new List<object> { input }, ["Node"] = node, ["Store"] = store });
            Assert.That(market.OrderEvents, Is.Empty, $"an input on another node's disk, held to {node ?? "none"}");
        }
        var own = new MarketHarness();
        var kept = new Dictionary<string, object> { ["Key"] = "data/train.txt", ["Bytes"] = 10L, ["Store"] = "local:lab-b:/srv/team" };
        own.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L, ["Inputs"] = new List<string> { "store:data/train.txt" }, ["ResolvedInputs"] = new List<object> { kept }, ["Node"] = "lab-b", ["Store"] = "local:lab-b:/srv/team" });
        Assert.That(own.OrderEvents.OfType<InputsResolvedV2>().Single().Inputs.Single().Store, Is.EqualTo("local:lab-b:/srv/team"), "an input on the disk of the node the order is held to");

        var output = new MarketHarness();
        output.NodeUp();
        output.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L });
        output.Place();
        output.Fact("JobStarted", "f-start");
        output.Fact("JobFinished", "f-end");
        output.Send("store-job-output", new Dictionary<string, dynamic?> { ["Files"] = new List<object> { new Dictionary<string, object> { ["Path"] = "f0", ["Bytes"] = 9L, ["Offset"] = 512L } }, ["Bytes"] = 9L, ["Archive"] = "output.tar", ["Sha256"] = new string('a', 64), ["Store"] = "local:lab-a:/srv/team" });
        Assert.That(output.OrderEvents.OfType<OutputsStoredV3>(), Is.Empty, "an output on a node's disk for an order held to no node");
    }

    [Test]
    public void An_order_held_to_its_stores_node_ends_when_that_node_fails_it_rather_than_waiting_for_no_other()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = 1024L, ["Node"] = "lab-b", ["Store"] = "local:lab-b:/srv/team" });
        _market.Send("place-job", new Dictionary<string, dynamic?> { ["NodeId"] = NodeIds.Of(MarketHarness.Orderer, "lab-b"), ["Node"] = "lab-b", ["NodeTenantId"] = MarketHarness.Orderer, ["Device"] = "gpu-0" });
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "inputs-not-fetched" });
        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>(), Is.Empty);
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Does.StartWith("its inputs were not fetched within storage.input_seconds; it can run only on lab-b"));
        Assert.That(_market.OrderEvents.OfType<RunMeteredV1>().Single().Cause, Is.EqualTo(RunMeteredV1.Job), "metered as the job's own end, never as the node's");
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "inputs-not-fetched" });
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Count(), Is.EqualTo(1), "a second fail adds nothing");
    }

    [Test]
    public void An_order_with_no_disk_keeps_no_output()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["KeepDays"] = 7, ["DiskBytes"] = null });
        _market.Send("set-job-output-keep");
        Assert.That(_market.OrderEvents.OfType<OutputKeepSetV1>(), Is.Empty);
    }

    private IEnumerable<long> ResultsSet() => _market.OrderEvents.OfType<OrderResultsSetV1>().Select(e => e.Bytes);

    [Test]
    public void An_ended_orders_results_are_set_each_time_with_their_bytes_and_cleared_once()
    {
        Started();
        Ended();
        _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["SenderId"] = "user-ada", ["SenderKind"] = "person" });
        var set = _market.OrderEvents.OfType<OrderResultsSetV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(set.Bytes, Is.EqualTo(2048));
            Assert.That(set.SetAt, Is.EqualTo(_market.Now));
            Assert.That(set.Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer));
            Assert.That(set.Metadata["sender-id"], Is.EqualTo("user-ada"));
        });
        _market.Send("record-order-results");
        Assert.That(ResultsSet(), Is.EqualTo(new long[] { 2048 }), "the same command delivered again records nothing");
        _market.Now = _market.Now.AddSeconds(1);
        _market.Send("record-order-results");
        _market.Now = _market.Now.AddSeconds(1);
        _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["Bytes"] = 0L });
        _market.Now = _market.Now.AddSeconds(1);
        _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["Bytes"] = 0L });
        Assert.That(ResultsSet(), Is.EqualTo(new long[] { 2048, 2048, 0 }), "the same results set again later are a new set, and clearing none records nothing");
    }

    [Test]
    public void A_results_command_older_than_the_last_set_is_a_redelivery_and_records_nothing()
    {
        Started();
        Ended();
        var first = _market.Now;
        _market.Send("record-order-results");
        _market.Now = first.AddSeconds(5);
        _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["Bytes"] = 100L });
        _market.Now = first;
        _market.Send("record-order-results");
        _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["Bytes"] = 0L });
        Assert.That(ResultsSet(), Is.EqualTo(new long[] { 2048, 100 }), "a set or a clear stamped before the last set does not undo it");
    }

    [Test]
    public void Results_are_set_only_on_the_accounts_own_ended_order_and_the_schema_bounds_them_to_256_KiB()
    {
        _market.Send("record-order-results");
        Started();
        _market.Send("record-order-results");
        Assert.That(ResultsSet(), Is.Empty, "no order, then a running one");
        Ended();
        _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["TenantId"] = "acct-eve" });
        _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["Bytes"] = 0L });
        Assert.That(ResultsSet(), Is.Empty, "another account's, or clearing none");
        _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["Bytes"] = 256L * 1024 });
        Assert.That(ResultsSet(), Is.EqualTo(new long[] { 256 * 1024 }));
        Assert.Throws<ArgumentException>(() => _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["Bytes"] = 256L * 1024 + 1 }));
        Assert.Throws<ArgumentException>(() => _market.Send("record-order-results", new Dictionary<string, dynamic?> { ["Bytes"] = -1L }));
    }

    private void Stored()
    {
        Started();
        Ended();
        _market.Send("store-job-output");
    }

    private IEnumerable<(string Path, string? Name)> Named() => _market.OrderEvents.OfType<OutputFileNamedV1>().Select(e => (e.Path, e.Name));

    [Test]
    public void A_stored_outputs_file_is_named_once_on_the_orders_stream_with_who_named_it()
    {
        Stored();
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["SenderId"] = "user-ada", ["SenderKind"] = "person" });
        _market.Send("set-job-output-name");
        var named = _market.OrderEvents.OfType<OutputFileNamedV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((named.Path, named.Name), Is.EqualTo(("checkpoint.pt", (string?)"first good run")));
            Assert.That(named.NamedAt, Is.EqualTo(_market.Now));
            Assert.That(named.Metadata["tenant-id"], Is.EqualTo(MarketHarness.Orderer));
            Assert.That(named.Metadata["sender-id"], Is.EqualTo("user-ada"));
        });
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Path"] = "20261126-161634/checkpoint.pt", ["Name"] = "  best so far  " });
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Name"] = "second look" });
        Assert.That(Named(), Is.EqualTo(new[] { ("checkpoint.pt", (string?)"first good run"), ("20261126-161634/checkpoint.pt", "best so far"), ("checkpoint.pt", "second look") }));
    }

    [Test]
    public void A_cleared_name_gives_the_file_back_its_made_name_and_a_second_clear_records_nothing()
    {
        Stored();
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Name"] = null });
        _market.Send("set-job-output-name");
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Name"] = null });
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Name"] = "   " });
        _market.Send("set-job-output-name");
        Assert.That(Named(), Is.EqualTo(new[] { ("checkpoint.pt", (string?)"first good run"), ("checkpoint.pt", null), ("checkpoint.pt", "first good run") }),
            "clearing an unnamed file records nothing, and once cleared it is named again");
    }

    [Test]
    public void Only_a_stored_output_of_the_accounts_own_order_is_named()
    {
        _market.Send("set-job-output-name");
        Started();
        Ended();
        _market.Send("set-job-output-name");
        Assert.That(Named(), Is.Empty, "no order, then an output pending");
        _market.Send("store-job-output");
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["TenantId"] = "acct-eve" });
        Assert.That(Named(), Is.Empty, "another account's order");
        _market.Send("forget-job-output");
        _market.Send("set-job-output-name");
        Assert.That(Named(), Is.Empty, "a forgotten output");
    }

    [Test]
    public void A_path_that_is_not_relative_names_nothing()
    {
        Stored();
        foreach (var path in new[] { "/etc/passwd", "../checkpoint.pt", "runs/../../checkpoint.pt", "./checkpoint.pt", "runs//checkpoint.pt", "runs/", @"runs\checkpoint.pt", "check\u0001point.pt" })
            _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Path"] = path });
        Assert.That(Named(), Is.Empty);
    }

    [Test]
    public void A_name_longer_than_80_once_normalised_records_nothing_and_never_clears()
    {
        Stored();
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Name"] = new string('a', 80) });
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Name"] = string.Concat(Enumerable.Repeat("\U0001F600", 80)) });
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Name"] = " \u0007tidy\u0007 " });
        Assert.That(Named(), Is.EqualTo(new[] { ("checkpoint.pt", (string?)new string('a', 80)), ("checkpoint.pt", "tidy") }),
            "80 characters the schema allows that are 160 once bounded as InputText bounds them keep the name held");
    }

    [Test]
    public void A_new_file_past_the_bound_of_named_files_records_nothing()
    {
        Stored();
        for (var i = 0; i <= Domain.Aggregates.Ordering.MaxFiles; i++)
            _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Path"] = $"f{i}.pt" });
        _market.Send("set-job-output-name", new Dictionary<string, dynamic?> { ["Path"] = "f0.pt", ["Name"] = "renamed" });
        var named = Named().ToList();
        Assert.That(named, Has.Count.EqualTo(Domain.Aggregates.Ordering.MaxFiles + 1));
        Assert.That(named[^1], Is.EqualTo(("f0.pt", (string?)"renamed")), "a file named already is named again");
    }

    [Test]
    public void A_stored_output_expires_once_with_its_reason_and_reads_forgotten()
    {
        Started();
        Ended();
        _market.Send("expire-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputExpiredV1>(), Is.Empty, "pending");
        _market.Send("store-job-output");
        _market.Send("expire-job-output", new Dictionary<string, dynamic?> { ["TenantId"] = "acct-eve" });
        _market.Send("expire-job-output");
        _market.Send("expire-job-output");
        _market.Send("forget-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputExpiredV1>().Single().Reason, Does.StartWith("it expired after 30 days"));
        Assert.That(_market.OrderEvents.OfType<OutputForgottenV1>(), Is.Empty, "it is forgotten already");
    }

    [Test]
    public void The_nodes_own_truncation_flag_is_kept_as_the_listings()
    {
        Started();
        Ended();
        _market.Send("store-job-output", new Dictionary<string, dynamic?> { ["FilesTruncated"] = true });
        Assert.That(_market.OrderEvents.OfType<OutputsStoredV1>().Single().FilesTruncated, Is.True);
    }

    [Test]
    public void An_order_taken_before_disks_expects_no_output()
    {
        _market.NodeUp();
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["DiskBytes"] = null });
        _market.Place();
        _market.Fact("JobStarted", "f-start");
        _market.Fact("JobFinished", "f-end");
        _market.Send("fail-job-output");
        _market.Send("store-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputFailedV1>().Concat<Evento.Event>(_market.OrderEvents.OfType<OutputsStoredV1>()), Is.Empty);
    }
}
