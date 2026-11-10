using Domain.Events;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An order by an offer or a filter (behavioralstate/spec#252): JobQueuedV9 records what it asked for and the offers it accepts, each at
/// the price it had when the order was queued with its model and the device names its cards are matched by, and no size; it is billed at
/// the highest accepted price until its placement (spec#253) names the offer its card sells as, as JobPlacedV3, which sets that offer's price.
/// An order by size stays on the versions it always was, and names no offer.
/// </summary>
public class OfferOrderTests
{
    private const string Second = "6c1d7b8f-2e3a-4f4b-8c9d-8e7f6a5b4c3d";
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    private static Dictionary<string, object> Offer(string offer, decimal price) =>
        new() { ["Offer"] = offer, ["PricePerSecond"] = price, ["Model"] = offer.ToUpperInvariant(), ["DeviceNames"] = new List<string> { $"NVIDIA {offer}" } };

    private static (string, decimal, string, string) Shape(AcceptedOffer a) => (a.Offer, a.PricePerSecond, a.Model, string.Join("|", a.DeviceNames));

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
            Assert.That(queued.Accepted.Select(Shape), Is.EqualTo(new[] { ("rtx-3090", 0.00008m, "RTX-3090", "NVIDIA rtx-3090"), ("rtx-4090", 0.00011m, "RTX-4090", "NVIDIA rtx-4090"), ("rtx-5090", 0.00019m, "RTX-5090", "NVIDIA rtx-5090") }));
            Assert.That((queued.MemoryBytes, queued.ComputeApi, queued.ComputeVersion, queued.Currency), Is.EqualTo((25769803776L, "cuda", "12.4", "EUR")), "the floors of what it asked for");
            Assert.That((queued.DiskBytes, queued.Land, queued.Port, queued.Endpoint), Is.EqualTo(((long?)1024L, true, (int?)11434, "https://order.run.windlet.io")));
            Assert.That(typeof(JobQueuedV9).GetProperty("Size"), Is.Null, "the order names no size");
            Assert.That((queued.SenderId, queued.QueuedAt), Is.EqualTo(("acct-ada", MarketHarness.Start)));
        });
    }

    [Test]
    public void An_order_by_a_filter_with_floors_for_a_nodes_image_room_and_link_is_taken_on_the_eleventh_version()
    {
        _market.Send("run-job", ByFilter(new() { ["DiskBytes"] = 1024L, ["ImageRoomFloorBytes"] = 50L << 30, ["DownloadFloorBytesPerSecond"] = 15_000_000L }));

        var queued = _market.OrderEvents.OfType<JobQueuedV11>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((queued.ImageRoomFloorBytes, queued.DownloadFloorBytesPerSecond), Is.EqualTo(((long?)(50L << 30), (long?)15_000_000L)));
            Assert.That((queued.Asked, queued.Accepted.Count, queued.DiskBytes), Is.EqualTo(("cuda-24gb", 3, (long?)1024L)), "with what the ninth version carries");
            Assert.That(_market.OrderEvents.OfType<JobQueuedV9>(), Is.Empty);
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
        _market.Place(offer: "rtx-4090");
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

    [Test]
    public void An_offer_with_no_model_or_no_device_name_is_refused_by_its_schema()
    {
        var noModel = Offer("rtx-3090", 0.00008m); noModel["Model"] = " ";
        var noNames = Offer("rtx-3090", 0.00008m); noNames["DeviceNames"] = new List<string>();
        Assert.Multiple(() =>
        {
            Assert.That(() => _market.Send("run-job", ByFilter(new() { ["Accepted"] = new List<object> { noModel } })), Throws.ArgumentException);
            Assert.That(() => _market.Send("run-job", ByFilter(new() { ["Accepted"] = new List<object> { noNames } })), Throws.ArgumentException);
        });
        Assert.That(_market.OrderEvents, Is.Empty);
    }

    [Test]
    public void A_filter_order_placed_as_one_of_its_offers_is_billed_at_that_offers_queued_price_from_its_placement()
    {
        _market.NodeUp();
        _market.Send("run-job", ByFilter());
        _market.Place(offer: "rtx-3090");
        _market.Fact("JobStarted", "fact-started");
        _market.Advance(TimeSpan.FromSeconds(100));
        _market.Fact("JobFinished", "fact-finished");

        var placed = _market.OrderEvents.OfType<JobPlacedV3>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((placed.Offer, placed.Model, placed.PricePerSecond, placed.Device), Is.EqualTo(("rtx-3090", "RTX-3090", 0.00008m, "gpu-0")));
            Assert.That(_market.OrderEvents.OfType<RunMeteredV1>().Single().PricePerSecond, Is.EqualTo(0.00008m), "the price set at placement, not the highest accepted");
        });
    }

    [Test]
    public void An_order_by_an_offer_or_a_filter_is_never_placed_as_an_offer_it_does_not_accept_or_as_none()
    {
        _market.NodeUp();
        _market.Send("run-job", ByFilter(new() { ["Asked"] = "rtx-4090", ["Accepted"] = new List<object> { Offer("rtx-4090", 0.0004m) } }));
        _market.Place(offer: "rtx-3090");
        _market.Place();

        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>().Concat<object>(_market.OrderEvents.OfType<JobPlacedV1>()), Is.Empty);
    }

    [Test]
    public void An_order_by_size_is_never_placed_naming_an_offer()
    {
        _market.NodeUp();
        _market.Send("run-job");
        _market.Place(offer: "rtx-3090");
        _market.Place();

        Assert.That(_market.OrderEvents.OfType<JobPlacedV1>().Single().Device, Is.EqualTo("gpu-0"));
        Assert.That(_market.OrderEvents.OfType<JobPlacedV3>(), Is.Empty);
    }

    [Test]
    public void A_filter_order_queued_again_off_its_card_is_priced_at_the_highest_accepted_until_it_is_placed_again()
    {
        _market.NodeUp();
        _market.Send("run-job", ByFilter());
        _market.Place(offer: "rtx-3090");
        _market.Fact("JobFailed", "fact-failed", new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId, ["reason"] = "the node that ran it was restarted" });
        _market.Send("stop-job");

        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>().ToList(), Has.Count.EqualTo(1));
        Assert.That(_market.OrderEvents.OfType<RunMeteredV1>().Single().PricePerSecond, Is.EqualTo(0.00019m), "the card it left no longer prices it");
    }
    private static readonly string OwnNode = Domain.Services.NodeIds.Of(MarketHarness.Orderer, MarketHarness.NodeName);

    private void OwnNodeUp()
    {
        _market.Send("register-node", new Dictionary<string, dynamic?> { ["TenantId"] = MarketHarness.Orderer });
        _market.Send("mark-node-up", new Dictionary<string, dynamic?> { ["TenantId"] = MarketHarness.Orderer });
    }

    private void PlaceOnOwn(string offer) =>
        _market.Send("place-job", new Dictionary<string, dynamic?> { ["NodeId"] = OwnNode, ["NodeTenantId"] = MarketHarness.Orderer, ["Offer"] = offer });

    private void OwnFact(string type, string id, string? reason = null) => _market.Send("report-facts", new Dictionary<string, dynamic?>
    {
        ["TenantId"] = MarketHarness.Orderer,
        ["Facts"] = new List<object>
        {
            new Dictionary<string, object?>
            {
                ["specversion"] = "1.0", ["id"] = id, ["source"] = $"best-peer/{MarketHarness.NodeName}", ["type"] = type,
                ["data"] = reason is null ? new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId } : new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId, ["reason"] = reason }
            }
        }
    });

    [Test]
    public void A_filter_order_placed_on_its_own_accounts_node_costs_nothing_with_its_seconds_metered()
    {
        OwnNodeUp();
        _market.Send("run-job", ByFilter());
        PlaceOnOwn("rtx-4090");
        OwnFact("JobStarted", "own-started");
        _market.Advance(TimeSpan.FromSeconds(50));
        OwnFact("JobFinished", "own-finished");

        var metered = _market.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.That((metered.Seconds, metered.PricePerSecond, metered.AmountMillionths), Is.EqualTo((50L, 0m, 0L)), "spec#293: an own node prices an order by filter at nothing");
    }

    [Test]
    public void An_order_its_own_node_gave_back_and_another_accounts_node_ran_is_billed_at_that_offers_price()
    {
        OwnNodeUp();
        _market.NodeUp();
        _market.Send("run-job", ByFilter());
        PlaceOnOwn("rtx-4090");
        OwnFact("JobFailed", "own-failed", "the node that ran it was restarted");
        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>().ToList(), Has.Count.EqualTo(1));
        _market.Place(offer: "rtx-3090");
        _market.Fact("JobStarted", "host-started");
        _market.Advance(TimeSpan.FromSeconds(100));
        _market.Fact("JobFinished", "host-finished");

        var metered = _market.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.That((metered.PricePerSecond, metered.AmountMillionths), Is.EqualTo((0.00008m, 8_000L)), "the node that ran it was another account's");
    }
}
