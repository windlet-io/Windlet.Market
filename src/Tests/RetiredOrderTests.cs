using Domain.Events;
using Evento;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// Orders by size, on the streams from before spec#373: their events stay readable, so an order queued by size is placed no more but its
/// stop still ends it, and one placed already runs to its end and is metered as it always was.
/// </summary>
public class RetiredOrderTests
{
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    private static Dictionary<string, string> Meta() =>
        new() { ["$correlationId"] = MarketHarness.OrderId, ["tenant-id"] = MarketHarness.Orderer, ["source"] = "market" };

    private static readonly DateTime Queued = MarketHarness.Start.AddMinutes(-5);

    private static IEnumerable<TestCaseData> BySize()
    {
        yield return new TestCaseData(new JobQueuedV1(MarketHarness.Orderer, "gpu-24g", "x/y:1", [], 600, 24L << 30, "cuda", null, 0.0004m, "EUR", null, null, Queued, Meta())).SetName("JobQueuedV1");
        yield return new TestCaseData(new JobQueuedV3(MarketHarness.Orderer, "gpu-24g", "x/y:1", [], 600, 24L << 30, "cuda", null, 28L << 30, 100L << 30, [], 0.0004m, "EUR", null, null, Queued, Meta())).SetName("JobQueuedV3");
        yield return new TestCaseData(new JobQueuedV10(MarketHarness.Orderer, "gpu-24g", "x/y:1", [], 600, 24L << 30, "cuda", null, 28L << 30, 100L << 30, 500L, 50L << 30, 15_000_000L, [],
            null, null, null, null, true, 0.0004m, "EUR", null, null, Queued, Meta())).SetName("JobQueuedV10");
    }

    [TestCaseSource(nameof(BySize))]
    public void An_order_queued_by_size_is_placed_no_more_and_its_stop_still_ends_it(Event queued)
    {
        _market.Store.EventStore[MarketHarness.OrderId] = [queued];
        _market.NodeUp();

        _market.Place();
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>(), Is.Empty, "it accepts no offer");

        _market.Send("stop-job");
        Assert.That(_market.OrderEvents.OfType<JobStoppedV1>().Single().Reason, Is.EqualTo("stopped by its client"));
    }

    private static IEnumerable<TestCaseData> PlacedBySize()
    {
        var v1 = new JobQueuedV1(MarketHarness.Orderer, "gpu-24g", "x/y:1", [], 600, 24L << 30, "cuda", null, 0.0004m, "EUR", null, null, Queued, Meta());
        yield return new TestCaseData(v1, new JobPlacedV1(MarketHarness.NodeId, MarketHarness.NodeName, MarketHarness.Host, "gpu-0", Queued, Meta())).SetName("JobPlacedV1");
        var v3 = new JobQueuedV3(MarketHarness.Orderer, "gpu-24g", "x/y:1", [], 600, 24L << 30, "cuda", null, 28L << 30, 100L << 30, [], 0.0004m, "EUR", null, null, Queued, Meta());
        yield return new TestCaseData(v3, new JobPlacedV2(MarketHarness.NodeId, MarketHarness.NodeName, MarketHarness.Host, "gpu-0", 100L << 30, Queued, Meta())).SetName("JobPlacedV2");
    }

    [TestCaseSource(nameof(PlacedBySize))]
    public void An_order_placed_by_size_runs_to_its_end_and_is_metered_at_its_price_on_its_node(Event queued, Event placed)
    {
        _market.Store.EventStore[MarketHarness.OrderId] = [queued, placed];
        _market.NodeUp();

        _market.Fact("JobStarted", "f-start");
        _market.Advance(TimeSpan.FromSeconds(100));
        _market.Fact("JobFinished", "f-end");

        var metered = _market.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.That((metered.Seconds, metered.PricePerSecond, metered.AmountMillionths, metered.NodeId), Is.EqualTo((100L, 0.0004m, 40_000L, MarketHarness.NodeId)));
    }
}
