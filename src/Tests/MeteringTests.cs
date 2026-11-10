using Domain.Aggregates;
using Domain.Events;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// An order's end is one metered fact, in the same append as the end (behavioralstate/spec#201, decision 16): the seconds it ran
/// from its start to its end on the platform's clock, the seconds billed, what ended it, its receipt's price and the amount in
/// whole millionths of its currency, rounded once. A job its node loses after its start bills nothing (decision 14).
/// </summary>
public class MeteringTests
{
    private const decimal Price = 0.0004m;
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup()
    {
        _market = new MarketHarness();
        _market.NodeUp();
        _market.OrderPlaced();
    }

    private RunMeteredV1 Metered() => _market.OrderEvents.OfType<RunMeteredV1>().Single();

    private void Started()
    {
        _market.Fact("JobStarted", "fact-started");
    }

    private void FailedOnTheNode(string factId, string reason) =>
        _market.Fact("JobFailed", factId, new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId, ["reason"] = reason });

    [Test]
    public void A_job_that_finished_is_metered_for_the_seconds_it_ran_at_its_price_in_the_same_append_as_its_end()
    {
        Started();
        var startedAt = _market.Now;
        _market.Advance(TimeSpan.FromSeconds(100));
        _market.Fact("JobFinished", "fact-finished");

        var metered = Metered();
        Assert.Multiple(() =>
        {
            Assert.That((metered.Seconds, metered.BilledSeconds, metered.Cause), Is.EqualTo((100L, 100L, RunMeteredV1.Job)));
            Assert.That((metered.PricePerSecond, metered.Currency, metered.AmountMillionths), Is.EqualTo((Price, "EUR", 40_000L)), "100 s at 0.0004 is 0.04, 40000 millionths");
            Assert.That((metered.StartedAt, metered.EndedAt, metered.NodeId), Is.EqualTo(((DateTime?)startedAt, _market.Now, MarketHarness.NodeId)));
            Assert.That(_market.OrderEvents.Last(), Is.SameAs(metered));
            Assert.That(_market.OrderEvents[^2], Is.InstanceOf<NodeFactReportedV1>(), "the end's fact, then its metering");
            Assert.That(metered.Metadata["$correlationId"], Is.EqualTo(MarketHarness.OrderId));
        });
    }

    [Test]
    public void A_job_on_a_node_of_its_own_account_costs_nothing_however_it_was_ordered_with_its_seconds_still_metered()
    {
        var own = new MarketHarness();
        var ownNode = Domain.Services.NodeIds.Of(MarketHarness.Orderer, MarketHarness.NodeName);
        own.Send("register-node", new Dictionary<string, dynamic?> { ["TenantId"] = MarketHarness.Orderer });
        own.Send("mark-node-up", new Dictionary<string, dynamic?> { ["TenantId"] = MarketHarness.Orderer });
        own.Send("run-job");
        own.Send("place-job", new Dictionary<string, dynamic?> { ["NodeId"] = ownNode, ["NodeTenantId"] = MarketHarness.Orderer });
        void Fact(string type, string id) => own.Send("report-facts", new Dictionary<string, dynamic?>
        {
            ["TenantId"] = MarketHarness.Orderer,
            ["Facts"] = new List<object> { new Dictionary<string, object?> { ["specversion"] = "1.0", ["id"] = id, ["source"] = $"best-peer/{MarketHarness.NodeName}", ["type"] = type, ["data"] = new Dictionary<string, object?> { ["job"] = MarketHarness.OrderId } } }
        });
        Fact("JobStarted", "own-started");
        own.Advance(TimeSpan.FromSeconds(100));
        Fact("JobFinished", "own-finished");

        var metered = own.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.Multiple(() =>
        {
            Assert.That((metered.Seconds, metered.BilledSeconds), Is.EqualTo((100L, 100L)), "its seconds are still metered");
            Assert.That((metered.PricePerSecond, metered.AmountMillionths), Is.EqualTo((0m, 0L)), "its own machine costs it nothing");
            Assert.That(metered.NodeId, Is.EqualTo(ownNode));
        });
    }

    [Test]
    public void The_amount_is_rounded_once_to_whole_millionths()
    {
        Started();
        _market.Advance(TimeSpan.FromSeconds(1.4));
        _market.Fact("JobFinished", "fact-finished");
        Assert.That((Metered().Seconds, Metered().AmountMillionths), Is.EqualTo((1L, 400L)), "whole seconds ran, 1 s at 0.0004 is 400 millionths");
    }

    [Test]
    public void A_job_that_failed_for_its_own_reason_is_billed_as_it_ran()
    {
        Started();
        _market.Advance(TimeSpan.FromSeconds(30));
        FailedOnTheNode("fact-failed", "exited 1");
        Assert.That((Metered().BilledSeconds, Metered().Cause, Metered().AmountMillionths), Is.EqualTo((30L, RunMeteredV1.Job, 12_000L)));
    }

    [Test]
    public void A_job_its_node_loses_after_its_start_is_billed_nothing_and_its_reason_is_kept_as_the_readers_know_it()
    {
        Started();
        _market.Advance(TimeSpan.FromSeconds(50));
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = Ordering.Why.NodeLost });

        var metered = Metered();
        Assert.That((metered.Seconds, metered.BilledSeconds, metered.Cause, metered.AmountMillionths), Is.EqualTo((50L, 0L, RunMeteredV1.Node, 0L)));
        Assert.That(_market.OrderEvents.OfType<JobFailedV1>().Single().Reason, Is.EqualTo(Ordering.NodeLostReason), "the projector and the pages read a lost order by these words");
    }

    [Test]
    public void A_job_its_node_fails_for_a_node_side_reason_after_its_start_is_billed_nothing()
    {
        Started();
        _market.Advance(TimeSpan.FromSeconds(50));
        FailedOnTheNode("fact-failed", "the node that ran it was restarted");
        Assert.That((Metered().Seconds, Metered().BilledSeconds, Metered().Cause), Is.EqualTo((50L, 0L, RunMeteredV1.Node)));
    }

    [Test]
    public void A_job_its_client_stops_is_billed_up_to_the_stop()
    {
        Started();
        _market.Advance(TimeSpan.FromSeconds(20));
        _market.Send("stop-job");
        _market.Advance(TimeSpan.FromSeconds(5));
        _market.Fact("JobStopped", "fact-stopped");
        Assert.That((Metered().Seconds, Metered().BilledSeconds, Metered().Cause), Is.EqualTo((25L, 25L, RunMeteredV1.Client)));
    }

    [Test]
    public void A_stop_its_node_never_confirmed_is_billed_up_to_the_ask_and_not_through_the_grace()
    {
        Started();
        _market.Advance(TimeSpan.FromSeconds(20));
        _market.Send("stop-job");
        _market.Advance(TimeSpan.FromSeconds(60));
        _market.Send("end-unconfirmed-stop");
        var metered = Metered();
        Assert.That((metered.Seconds, metered.BilledSeconds, metered.Cause, metered.AmountMillionths), Is.EqualTo((80L, 20L, RunMeteredV1.Client, 8_000L)),
            "it ran 80 s as the platform last knew it, and is billed the 20 s up to its client's stop");
    }

    [Test]
    public void A_stop_nobody_asked_for_before_the_start_is_the_jobs_end_and_after_it_the_nodes()
    {
        _market.Fact("JobStopped", "fact-stopped-early");
        Assert.That((Metered().Cause, Metered().Seconds), Is.EqualTo((RunMeteredV1.Job, 0L)), "nothing ran, so nothing is the node's fault to excuse");

        var market = new MarketHarness();
        market.NodeUp();
        market.OrderPlaced();
        market.Fact("JobStarted", "fact-started");
        market.Advance(TimeSpan.FromSeconds(30));
        market.Fact("JobStopped", "fact-stopped");
        var later = market.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.That((later.Cause, later.BilledSeconds), Is.EqualTo((RunMeteredV1.Node, 0L)));
    }

    [Test]
    public void An_order_that_never_started_is_metered_at_nothing()
    {
        var market = new MarketHarness();
        market.Send("run-job");
        market.Advance(TimeSpan.FromMinutes(10));
        market.Send("fail-job");

        var metered = market.OrderEvents.OfType<RunMeteredV1>().Single();
        Assert.That((metered.Seconds, metered.BilledSeconds, metered.AmountMillionths, metered.StartedAt, metered.NodeId), Is.EqualTo((0L, 0L, 0L, (DateTime?)null, (string?)null)));
    }

    [Test]
    public void An_order_ends_once_so_it_is_metered_once()
    {
        Started();
        _market.Advance(TimeSpan.FromSeconds(10));
        _market.Fact("JobFinished", "fact-finished");
        _market.Fact("JobFinished", "fact-finished");
        _market.Fact("JobFailed", "fact-later");
        _market.Send("fail-job", new Dictionary<string, dynamic?> { ["Why"] = Ordering.Why.NodeLost });
        Assert.That(_market.OrderEvents.OfType<RunMeteredV1>().ToList(), Has.Count.EqualTo(1));
    }

    [Test]
    public void An_order_requeued_after_its_node_failed_it_before_the_start_is_not_metered_until_it_ends()
    {
        FailedOnTheNode("fact-failed", "the node that ran it was restarted");
        Assert.That(_market.OrderEvents.OfType<JobRequeuedV1>().ToList(), Has.Count.EqualTo(1));
        Assert.That(_market.OrderEvents.OfType<RunMeteredV1>(), Is.Empty);
    }
}
