using System.Text.Json.Nodes;
using Adapter;
using CloudEventData;
using Domain.Events;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// Who sent a command (behavioralstate/spec#149): the edge's SenderId and SenderKind ride on the payload, which no schema
/// declares, and every event the command appends records them in its metadata as sender-id and sender-kind; an order keeps
/// who placed it from there. A sender the edge never writes is refused by name and appends nothing.
/// </summary>
public class SenderTests
{
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    private IEnumerable<(string?, string?)> Senders =>
        _market.Store.EventStore.Values.SelectMany(e => e).Select(e => (e.Metadata.TryGetValue(Sender.IdKey, out var id) ? id : null, e.Metadata.TryGetValue(Sender.KindKey, out var kind) ? kind : null));

    private CloudEventRequest Request(string sample, Dictionary<string, dynamic?>? edits = null, bool withoutSender = false)
    {
        var request = Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", edits ?? [], _market.Now);
        if (!withoutSender) return request;
        var data = JsonNode.Parse(request.Data.ToString()!)!.AsObject();
        data.Remove(Sender.IdField);
        data.Remove(Sender.KindField);
        request.Data = data.ToJsonString();
        return request;
    }

    [Test]
    public void An_order_placed_by_an_administrator_is_taken_and_its_fact_says_so_in_its_metadata_and_its_own_fields()
    {
        _market.Send("run-job", new Dictionary<string, dynamic?> { ["SenderId"] = "admin-1", ["SenderKind"] = "admin" });

        var queued = (JobQueuedV1)_market.OrderEvents.Single();
        Assert.That((queued.SenderId, queued.SenderKind), Is.EqualTo(("admin-1", "admin")));
        Assert.That(Senders, Is.EqualTo(new[] { ((string?)"admin-1", (string?)"admin") }));
    }

    [Test]
    public void A_node_registered_by_a_person_records_its_sender_and_a_command_that_names_none_records_none()
    {
        _market.Send("register-node", new Dictionary<string, dynamic?> { ["SenderId"] = "acct-ada", ["SenderKind"] = "person" });
        Assert.That(Senders, Is.Not.Empty);
        Assert.That(Senders, Is.All.EqualTo(((string?)"acct-ada", (string?)"person")));

        var before = Senders.Count();
        _market.Worker.Process(Request("run-job", withoutSender: true));
        Assert.That(Senders.Skip(before), Is.Not.Empty);
        Assert.That(Senders.Skip(before), Is.All.EqualTo(((string?)null, (string?)null)));
    }

    [Test]
    public void A_fact_the_market_decides_on_the_process_managers_command_still_names_that_command_as_its_sender()
    {
        _market.NodeUp();
        _market.Send("run-job");
        _market.Send("place-job", new Dictionary<string, dynamic?>
        {
            ["NodeId"] = MarketHarness.NodeId, ["Device"] = "gpu-0", ["SenderId"] = "market-pm", ["SenderKind"] = "system"
        });
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = "node-lost", ["SenderId"] = "market-pm", ["SenderKind"] = "system" });

        var decided = _market.OrderEvents.Where(e => e is JobPlacedV1 or JobRequeuedV1).ToList();
        Assert.That(decided.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(JobPlacedV1), nameof(JobRequeuedV1) }));
        Assert.That(decided.Select(e => (e.Metadata[Sender.IdKey], e.Metadata[Sender.KindKey], e.Metadata["tenant-id"])),
            Is.All.EqualTo(("market-pm", "system", MarketHarness.Orderer)));
        Assert.That(decided.SelectMany(e => e.Metadata.Keys), Has.None.EqualTo("command-type"), "the order's own metadata, the command's sender alone carried over");
    }

    [Test]
    public void An_order_stopped_past_its_deadline_and_ended_unconfirmed_names_the_process_manager_on_both_facts()
    {
        var pm = new Dictionary<string, dynamic?> { ["SenderId"] = "market-pm", ["SenderKind"] = "system" };
        _market.NodeUp();
        _market.OrderPlaced();
        _market.Send("stop-overdue-job", pm);
        _market.Advance(TimeSpan.FromMinutes(5));
        _market.Send("end-unconfirmed-stop", pm);

        var ended = _market.OrderEvents.Where(e => e is JobStoppingV1 or JobStoppedV1).ToList();
        Assert.That(ended.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(JobStoppingV1), nameof(JobStoppedV1) }));
        Assert.That(ended.Select(e => (e.Metadata[Sender.IdKey], e.Metadata[Sender.KindKey])), Is.All.EqualTo(("market-pm", "system")));
    }

    [Test]
    public void An_order_an_agent_placed_and_stopped_records_the_key_it_was_sent_with_on_every_fact()
    {
        var agent = new Dictionary<string, dynamic?> { ["SenderId"] = "acct-ada", ["SenderKind"] = "agent", ["SenderKey"] = "k-2", ["SenderKeyLabel"] = "ci runner" };
        _market.NodeUp();
        _market.Send("run-job", agent);
        _market.Place();
        _market.Send("stop-job", agent);

        var facts = _market.OrderEvents.Where(e => e.Metadata.TryGetValue(Sender.KindKey, out var kind) && kind == "agent").ToList();
        Assert.That(facts.Select(e => e.GetType().Name), Does.Contain(nameof(JobQueuedV1)).And.Contain(nameof(JobStoppingV1)));
        Assert.That(facts.Select(e => (e.Metadata[Sender.KeyKey], e.Metadata[Sender.KeyLabelKey])), Is.All.EqualTo(("k-2", "ci runner")),
            "which of the account's keys did it, by its id and its label, so it reads by its label once revoked (spec#311)");
    }

    private static readonly object[] Unkeyed =
    [
        new object?[] { "person", "k-2", "ci runner", "SenderKey" },
        new object?[] { "agent", null, "ci runner", "SenderKey" },
        new object?[] { "agent", " ", "ci runner", "SenderKey" },
        new object?[] { "agent", "k-2", null, "SenderKeyLabel" },
        new object?[] { "agent", "k-2", new string('a', Sender.IdMaxLength + 1), "SenderKeyLabel" },
    ];

    [TestCaseSource(nameof(Unkeyed))]
    public void A_key_the_edge_never_writes_is_refused_by_its_field_and_appends_nothing(string kind, string? key, string? label, string field)
    {
        var request = Request("run-job", new Dictionary<string, dynamic?> { ["SenderId"] = "acct-ada", ["SenderKind"] = kind, ["SenderKey"] = key, ["SenderKeyLabel"] = label });

        var refused = Assert.Throws<ArgumentException>(() => _market.Worker.Process(request))!;
        Assert.That(refused.Message, Does.Contain(field));
        Assert.That(_market.Store.EventStore.Values.SelectMany(e => e), Is.Empty);
    }

    private static readonly object[] Unsent =
    [
        new object?[] { "acct-ada", "root", "SenderKind" },
        new object?[] { "acct-ada", "Person", "SenderKind" },
        new object?[] { "acct-ada", null, "SenderKind" },
        new object?[] { null, "person", "SenderId" },
        new object?[] { 123, "person", "SenderId" },
        new object?[] { " ", "person", "SenderId" },
        new object?[] { new string('a', Sender.IdMaxLength + 1), "person", "SenderId" },
    ];

    [TestCaseSource(nameof(Unsent))]
    public void A_sender_the_edge_never_writes_is_refused_by_its_field_and_appends_nothing(object? id, string? kind, string field)
    {
        var request = Request("run-job", new Dictionary<string, dynamic?> { ["SenderId"] = id, ["SenderKind"] = kind });

        var refused = Assert.Throws<ArgumentException>(() => _market.Worker.Process(request))!;
        Assert.That(refused.Message, Does.Contain(field));
        Assert.That(_market.Store.EventStore.Values.SelectMany(e => e), Is.Empty);
    }
}
