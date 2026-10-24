using Adapter;
using Domain.Services;
using Evento;
using Microsoft.Extensions.Logging.Abstractions;

namespace Tests.Fakes;

/// <summary>
/// The market as the host wires it, in memory: the Worker and the clock writing through one observed repository into one view,
/// the Worker telling the view when a node was heard, every payload validated against the catalogue. The time is the test's.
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
    public MarketView View { get; } = new();
    public Worker Worker { get; }
    public MarketClock Clock { get; }
    public DateTime Now { get; set; } = Start;
    public ClockOptions Options { get; } = new() { NodeSilence = TimeSpan.FromSeconds(90), StopGrace = TimeSpan.FromSeconds(30), QueueWait = TimeSpan.FromSeconds(900) };

    public MarketHarness()
    {
        var repository = new ObservedRepository(Store, View);
        Worker = new Worker(repository, new WorkerOptions { UtcNow = () => Now, ReadingsRecordEvery = TimeSpan.FromSeconds(60), NodeHeard = View.Heard },
            NullLogger.Instance, SchemaCatalogue.FromDirectory());
        Clock = new MarketClock(repository, View, Options, Start, NullLogger.Instance);
    }

    /// <summary>Sends a sample through the Worker, at the harness's time (the CloudEvent's time is the edge's stamp, the command's $applies).</summary>
    public void Send(string sample, Dictionary<string, dynamic?>? edits = null) =>
        Worker.Process(Helpers.BuildCloudRequest($"./PayloadSamples/{sample}.json", edits ?? [], Now));

    public void Tick() => Clock.Tick(Now);

    public void Advance(TimeSpan by) => Now += by;

    public List<Event> Stream(string id) => Store.EventStore.TryGetValue(id, out var e) ? e : [];
    public List<Event> OrderEvents => Stream(OrderId);
    public List<Event> NodeEvents => Stream(NodeId);

    /// <summary>A node registered on the host's account that has reported its one device, gpu-0 (24 GiB, CUDA 12.6), free.</summary>
    public void NodeUp()
    {
        Send("register-node");
        Send("report-readings");
    }

    /// <summary>The sample order (24 GiB, CUDA 12.4 or newer, 600 s), queued and placed on the node by a tick.</summary>
    public void OrderPlaced()
    {
        Send("run-job");
        Tick();
    }

    /// <summary>A fact the node tells about the sample order.</summary>
    public void Fact(string type, string id, Dictionary<string, object?>? data = null)
    {
        var fact = new Dictionary<string, object?>
        {
            ["specversion"] = "1.0", ["id"] = id, ["source"] = $"best-peer/{NodeName}", ["type"] = type,
            ["data"] = data ?? new Dictionary<string, object?> { ["job"] = OrderId }
        };
        Send("report-facts", new Dictionary<string, dynamic?> { ["Facts"] = new List<object> { fact } });
    }
}
