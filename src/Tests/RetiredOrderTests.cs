using Domain.Events;
using Evento;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// Orders on the streams from before Windlet.Ui#234. Every version stays readable. An order queued by size is never placed now, but its stop
/// still ends it. One that was already placed runs to its end, is metered at its own price and currency, and keeps its output if it
/// asked for a disk. An order by an offer with node floors (JobQueuedV11) is still placed by its offer and runs, is metered and keeps its output as one queued now does.
/// </summary>
public class RetiredOrderTests
{
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    private static Dictionary<string, string> Meta() =>
        new() { ["$correlationId"] = MarketHarness.OrderId, ["tenant-id"] = MarketHarness.Orderer, ["source"] = "market" };

    private static readonly DateTime Queued = MarketHarness.Start.AddMinutes(-5);
    private const string Size = "gpu-24g";
    private const string Image = "x/y:1";
    private const long Memory = 24L << 30;
    private const long Disk = 100L << 30;
    private const decimal Price = 0.0004m;
    private const string Currency = "GBP";

    private static IEnumerable<(string Name, Event Queued, bool HasDisk)> BySize()
    {
        yield return ("JobQueuedV1", new JobQueuedV1(MarketHarness.Orderer, Size, Image, [], 600, Memory, "cuda", null, Price, Currency, null, null, Queued, Meta()), false);
        yield return ("JobQueuedV2", new JobQueuedV2(MarketHarness.Orderer, Size, Image, [], 600, Memory, "cuda", null, 28L << 30, Price, Currency, null, null, Queued, Meta()), false);
        yield return ("JobQueuedV3", new JobQueuedV3(MarketHarness.Orderer, Size, Image, [], 600, Memory, "cuda", null, 28L << 30, Disk, [], Price, Currency, null, null, Queued, Meta()), true);
        yield return ("JobQueuedV4", new JobQueuedV4(MarketHarness.Orderer, Size, Image, [], 600, Memory, "cuda", null, 28L << 30, Disk, 500L, [], Price, Currency, null, null, Queued, Meta()), true);
        yield return ("JobQueuedV6", new JobQueuedV6(MarketHarness.Orderer, Size, Image, [], 600, Memory, "cuda", null, 28L << 30, Disk, 500L, [], "none", [], Price, Currency, null, null, Queued, Meta()), true);
        yield return ("JobQueuedV7", new JobQueuedV7(MarketHarness.Orderer, Size, Image, [], 600, Memory, "cuda", null, 28L << 30, Disk, 500L, [], null, null, 8080, "http", Price, Currency, null, null, Queued, Meta()), true);
        yield return ("JobQueuedV8", new JobQueuedV8(MarketHarness.Orderer, Size, Image, [], 600, Memory, "cuda", null, 28L << 30, Disk, 500L, [], null, null, null, null, true, Price, Currency, null, null, Queued, Meta()), true);
        yield return ("JobQueuedV10", new JobQueuedV10(MarketHarness.Orderer, Size, Image, [], 600, Memory, "cuda", null, 28L << 30, Disk, 500L, 50L << 30, 15_000_000L, [],
            null, null, null, null, true, Price, Currency, null, null, Queued, Meta()), true);
    }

    private static IEnumerable<TestCaseData> Queues() => BySize().Select(v => new TestCaseData(v.Queued).SetName(v.Name));

    private static IEnumerable<TestCaseData> Placements() =>
        BySize().SelectMany(v => new[]
        {
            new TestCaseData(v.Queued, new JobPlacedV1(MarketHarness.NodeId, MarketHarness.NodeName, MarketHarness.Host, "gpu-0", Queued, Meta()), v.HasDisk).SetName($"{v.Name} placed by JobPlacedV1"),
            new TestCaseData(v.Queued, new JobPlacedV2(MarketHarness.NodeId, MarketHarness.NodeName, MarketHarness.Host, "gpu-0", Disk, Queued, Meta()), v.HasDisk).SetName($"{v.Name} placed by JobPlacedV2"),
        });

    [TestCaseSource(nameof(Queues))]
    public void An_order_queued_by_size_is_placed_no_more_and_its_stop_still_ends_it(Event queued)
    {
        _market.Store.EventStore[MarketHarness.OrderId] = [queued];
        _market.NodeUp();

        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>(), Is.Empty, "it accepts no offer");

        _market.Send("stop-job");
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>().Single().Reason, Is.EqualTo("stopped by its client"));
        var metered = _market.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.That((metered.Seconds, metered.AmountMillionths, metered.Currency), Is.EqualTo((0L, 0L, Currency)), "it never ran, in its own currency");
        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>(), Is.Empty, "it is ended");
    }

    [TestCaseSource(nameof(Placements))]
    public void An_order_placed_by_size_runs_to_its_end_and_is_metered_at_its_price_and_currency_on_its_node(Event queued, Event placed, bool hasDisk)
    {
        _market.Store.EventStore[MarketHarness.OrderId] = [queued, placed];
        _market.NodeUp();

        _market.Fact("JobStarted", "f-start");
        _market.Advance(TimeSpan.FromSeconds(100));
        _market.Fact("JobFinished", "f-end");

        var metered = _market.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.That((metered.Seconds, metered.PricePerSecond, metered.AmountMillionths, metered.Currency, metered.NodeId),
            Is.EqualTo((100L, Price, 40_000L, Currency, MarketHarness.NodeId)));

        _market.Send("store-job-output");
        Assert.That(_market.OrderEvents.OfType<OutputsStoredV1>().Count(), Is.EqualTo(hasDisk ? 1 : 0), hasDisk ? "its disk's output is stored" : "it had no disk to keep");
    }

    [Test]
    public void An_order_by_an_offer_with_node_floors_is_still_placed_by_its_offer_and_metered_in_its_currency_with_its_disk()
    {
        var accepted = new AcceptedOffer(MarketHarness.Offer, Price, "RTX 4090", ["NVIDIA GeForce RTX 4090"]);
        _market.Store.EventStore[MarketHarness.OrderId] =
        [
            new JobQueuedV11(MarketHarness.Orderer, MarketHarness.Offer, [accepted], Image, [], 600, Memory, "cuda", null, 28L << 30, Disk, 500L, 50L << 30, 15_000_000L, [],
                null, null, null, null, true, Currency, null, null, Queued, Meta())
        ];
        _market.NodeUp();

        _market.Place();
        _market.Fact("JobStarted", "f-start");
        _market.Advance(TimeSpan.FromSeconds(100));
        _market.Fact("JobFinished", "f-end");
        _market.Send("store-job-output");

        var placed = _market.OrderEvents.OfType<JobPlacedV3>().Single();
        Assert.That((placed.Offer, placed.PricePerSecond, placed.DiskBytes), Is.EqualTo((MarketHarness.Offer, Price, (long?)Disk)));
        var metered = _market.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.That((metered.Seconds, metered.PricePerSecond, metered.AmountMillionths, metered.Currency), Is.EqualTo((100L, Price, 40_000L, Currency)));
        Assert.That(_market.OrderEvents.OfType<OutputsStoredV1>().Count(), Is.EqualTo(1), "its disk's output is stored");
    }
}
