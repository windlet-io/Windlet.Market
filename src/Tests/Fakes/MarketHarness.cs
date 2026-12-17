using Adapter;
using Domain.Services;
using Evento;
using Microsoft.Extensions.Logging.Abstractions;

namespace Tests.Fakes;

/// <summary>
/// The market as the host wires it, in memory: the Worker writing through one repository, every payload validated against the
/// catalogue. What the market's process manager decides arrives as its commands, sent here like any other. The time is the test's.
/// </summary>
public sealed class MarketHarness
{
    public const string OrderId = "5b0c6a7e-1d2f-4e3a-9b8c-7d6e5f4a3b2c";
    public const string Orderer = "acct-ada";
    public const string Host = "acct-host";
    public const string NodeName = "lab-a";
    public static readonly string NodeId = NodeIds.Of(Host, NodeName);
    public static readonly DateTime Start = new(2026, 10, 24, 9, 0, 0, DateTimeKind.Utc);

    public InMemoryDomainRepository Store { get; } = new();
    public Worker Worker { get; }
    public DateTime Now { get; set; } = Start;

    public MarketHarness()
    {
        Worker = new Worker(Store, new WorkerOptions { UtcNow = () => Now }, NullLogger.Instance, SchemaCatalogue.FromDirectory());
    }

    /// <summary>Sends a sample through the Worker, at the harness's time (the CloudEvent's time is the edge's stamp, the command's $applies).</summary>
    public void Send(string sample, Dictionary<string, dynamic?>? edits = null) =>
        Worker.Process(Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", edits ?? [], Now));

    public void Advance(TimeSpan by) => Now += by;

    public List<Event> Stream(string id) => Store.EventStore.TryGetValue(id, out var e) ? e : [];
    public List<Event> OrderEvents => Stream(OrderId);
    public List<Event> NodeEvents => Stream(NodeId);

    /// <summary>A node registered on the host's account, heard by the process manager: up.</summary>
    public void NodeUp()
    {
        Send("register-node");
        Send("mark-node-up");
    }

    /// <summary>The offer the sample order accepts, its card's (run-job.json).</summary>
    public const string Offer = "rtx-4090";

    /// <summary>The process manager places the sample order (or another) on the node's gpu-0, as the accepted offer its card sells as.</summary>
    public void Place(string orderId = OrderId, string device = "gpu-0", string? offer = Offer) =>
        Send("place-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = orderId, ["NodeId"] = NodeId, ["Device"] = device, ["Offer"] = offer });

    /// <summary>The sample order, queued and placed on the node.</summary>
    public void OrderPlaced()
    {
        Send("run-job");
        Place();
    }

    /// <summary>A fact the node tells about the sample order.</summary>
    public void Fact(string type, string id, Dictionary<string, object?>? data = null)
    {
        var fact = new Dictionary<string, object?>
        {
            ["specversion"] = "1.0", ["id"] = id, ["source"] = $"windlet-node/{NodeName}", ["type"] = type,
            ["data"] = data ?? new Dictionary<string, object?> { ["job"] = OrderId }
        };
        Send("report-facts", new Dictionary<string, dynamic?> { ["Facts"] = new List<object> { fact } });
    }
}
