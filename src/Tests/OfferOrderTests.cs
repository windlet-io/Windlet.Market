using Domain.Events;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An order by an offer or a filter (behavioralstate/spec#252): JobQueuedV9 records what it asked for and the offers it accepts, each at
/// the price it had when the order was queued, and no size; it is billed at the highest accepted price until its placement sets one.
/// An order by size stays on the version it always was.
/// </summary>
public class OfferOrderTests
{
    private const string Second = "6c1d7b8f-2e3a-4f4b-8c9d-8e7f6a5b4c3d";
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    private static Dictionary<string, object> Offer(string offer, decimal price) => new() { ["Offer"] = offer, ["PricePerSecond"] = price };

    private static Dictionary<string, dynamic?> ByFilter(Dictionary<string, dynamic?>? more = null)
    {
        var fields = new Dictionary<string, dynamic?>
        {
            ["Size"] = null, ["Asked"] = "cuda-24gb", ["PricePerSecond"] = 0.00019m,
            ["Accepted"] = new List<object> { Offer("rtx-3090", 0.00008m), Offer("rtx-4090", 0.00011m), Offer("rtx-5090", 0.00019m) }
        };
        foreach (var (k, v) in more ?? []) fields[k] = v;
        return fields;
    }

    [Test]
    public void An_order_by_a_filter_is_taken_on_the_ninth_version_with_what_it_asked_for_and_its_accepted_offers_and_no_size()
    {
        _market.Send("run-job", ByFilter(new() { ["DiskBytes"] = 1024L, ["Land"] = true, ["Port"] = 11434, ["Endpoint"] = "https://order.run.windlet.io" }));
        _market.Send("run-job", ByFilter());

        var queued = _market.OrderEvents.OfType<JobQueuedV9>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(_market.OrderEvents, Has.Count.EqualTo(1), "a redelivery adds nothing");
            Assert.That(queued.Asked, Is.EqualTo("cuda-24gb"));
            Assert.That(queued.Accepted, Is.EqualTo(new[] { new AcceptedOffer("rtx-3090", 0.00008m), new AcceptedOffer("rtx-4090", 0.00011m), new AcceptedOffer("rtx-5090", 0.00019m) }));
            Assert.That((queued.MemoryBytes, queued.ComputeApi, queued.ComputeVersion, queued.Currency), Is.EqualTo((25769803776L, "cuda", "12.4", "EUR")), "the floors of what it asked for");
            Assert.That((queued.DiskBytes, queued.Land, queued.Port, queued.Endpoint), Is.EqualTo(((long?)1024L, true, (int?)11434, "https://order.run.windlet.io")));
            Assert.That(typeof(JobQueuedV9).GetProperty("Size"), Is.Null, "the order names no size");
            Assert.That((queued.SenderId, queued.QueuedAt), Is.EqualTo(("acct-ada", MarketHarness.Start)));
        });
    }

    [Test]
    public void An_order_by_size_stays_on_the_version_it_always_was()
    {
        _market.Send("run-job");

        Assert.That(_market.OrderEvents.Single(), Is.InstanceOf<JobQueuedV1>());
    }

    [Test]
    public void An_order_naming_a_size_and_an_offer_or_neither_is_refused_by_its_schema()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => _market.Send("run-job", ByFilter(new() { ["Size"] = "gpu-24g" })), Throws.ArgumentException);
            Assert.That(() => _market.Send("run-job", new Dictionary<string, dynamic?> { ["Size"] = null }), Throws.ArgumentException);
            Assert.That(() => _market.Send("run-job", ByFilter(new() { ["Accepted"] = null })), Throws.ArgumentException, "an offer's order names the offers it accepts");
            Assert.That(() => _market.Send("run-job", ByFilter(new() { ["Accepted"] = new List<object>() })), Throws.ArgumentException);
        });
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void An_offer_accepted_twice_adds_nothing()
    {
        _market.Send("run-job", ByFilter(new() { ["Accepted"] = new List<object> { Offer("rtx-3090", 0.00008m), Offer("rtx-3090", 0.00001m) } }));

        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void An_order_by_an_offer_bills_at_its_accepted_price_and_one_by_a_filter_at_the_highest_until_placement_sets_one()
    {
        _market.NodeUp();
        _market.Send("run-job", ByFilter(new() { ["Asked"] = "rtx-4090", ["Accepted"] = new List<object> { Offer("rtx-4090", 0.0004m) } }));
        _market.Place();
        _market.Fact("JobStarted", "fact-started");
        _market.Advance(TimeSpan.FromSeconds(100));
        _market.Fact("JobFinished", "fact-finished");

        _market.Send("run-job", ByFilter(new() { ["CorrelationId"] = Second }));
        _market.Send("stop-job", new Dictionary<string, dynamic?> { ["CorrelationId"] = Second });

        Assert.Multiple(() =>
        {
            Assert.That(_market.OrderEvents.OfType<RunMeteredV1>().Single().PricePerSecond, Is.EqualTo(0.0004m));
            Assert.That(_market.Stream(Second).OfType<RunMeteredV1>().Single().PricePerSecond, Is.EqualTo(0.00019m), "the highest of the filter's offers, the price its cap holds");
        });
    }
}
