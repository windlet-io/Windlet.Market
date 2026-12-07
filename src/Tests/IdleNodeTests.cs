using Domain.Events;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// A node's idle stretches (Windlet.Ui#204) through the Worker with the in-memory repository: told once by the market's process
/// manager for an open, up node with nothing to run, ended when an order is placed on it, and ended with no event when the
/// node is closed, retired or lost. Assertions read the EVENTS the repository stored.
/// </summary>
public class IdleNodeTests
{
    private static readonly DateTime Since = new(2026, 10, 24, 8, 0, 0, DateTimeKind.Utc);
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    private List<NodeIdledV1> Idled => _market.NodeEvents.OfType<NodeIdledV1>().ToList();
    private List<NodeIdleEndedV1> Ended => _market.NodeEvents.OfType<NodeIdleEndedV1>().ToList();
    private static Dictionary<string, dynamic?> SinceOf(DateTime since) => new() { ["Since"] = since.ToString("O") };

    /// <summary>A node onboarded on the fleet, opened by an administrator and heard: open and up, with the key its machine made.</summary>
    private void OpenAndUp()
    {
        _market.Send("onboard-node");
        _market.Send("claim-onboarding");
        _market.Send("open-node");
        _market.Send("mark-node-up");
    }

    [Test]
    public void An_open_node_that_is_up_with_a_key_is_idle_once_with_since_when_and_when_it_was_told()
    {
        OpenAndUp();
        _market.Advance(TimeSpan.FromHours(2));

        _market.Send("mark-node-idle");

        var idled = Idled.Single();
        Assert.That((idled.Since, idled.Since.Kind, idled.IdledAt), Is.EqualTo((Since, DateTimeKind.Utc, _market.Now)));
        Assert.That((idled.Metadata["$correlationId"], idled.Metadata["tenant-id"]), Is.EqualTo((MarketHarness.NodeId, MarketHarness.Host)));
        Assert.That(_market.NodeEvents.Last(), Is.SameAs(idled), "one event, the idle one");
    }

    [Test]
    public void A_node_registered_on_an_account_is_idle_too_since_it_takes_orders_while_it_holds_a_key()
    {
        _market.NodeUp();
        _market.Send("mark-node-idle");
        Assert.That(Idled, Has.Count.EqualTo(1));
    }

    [Test]
    public void A_redelivery_or_a_later_since_tells_nothing_while_the_node_is_idle()
    {
        OpenAndUp();
        _market.Send("mark-node-idle");
        _market.Send("mark-node-idle");
        _market.Advance(TimeSpan.FromHours(3));
        _market.Send("mark-node-idle", SinceOf(_market.Now.AddHours(-1)));
        _market.Send("mark-node-up");

        Assert.That(Idled.Single().Since, Is.EqualTo(Since), "one event for the stretch, the first told");
    }

    [Test]
    public void An_order_placed_ends_the_stretch_once_and_the_next_idle_is_told_again()
    {
        OpenAndUp();
        _market.Send("mark-node-active");
        Assert.That(Ended, Is.Empty, "a node never said idle has no stretch to end");

        _market.Send("mark-node-idle");
        _market.Advance(TimeSpan.FromMinutes(10));
        var endedAt = _market.Now;
        _market.Send("mark-node-active");
        _market.Send("mark-node-active");

        var ended = Ended.Single();
        Assert.That(ended.EndedAt, Is.EqualTo(endedAt));
        Assert.That((ended.Metadata["$correlationId"], ended.Metadata["tenant-id"]), Is.EqualTo((MarketHarness.NodeId, MarketHarness.Host)));

        _market.Advance(TimeSpan.FromHours(5));
        var later = _market.Now.AddHours(-4);
        _market.Send("mark-node-idle", SinceOf(later));
        Assert.That(Idled.Select(e => e.Since), Is.EqualTo(new[] { Since, later }), "a new stretch is told again");
        _market.Send("mark-node-active");
        _market.Send("mark-node-idle", SinceOf(later));
        _market.Send("mark-node-idle");
        Assert.That(Idled.Select(e => e.Since), Is.EqualTo(new[] { Since, later }), "a stretch that ended is not told again by its command redelivered, nor by an older one: only a later since starts the next");
        Assert.That(_market.NodeEvents.Skip(4).Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(NodeIdledV1), nameof(NodeIdleEndedV1), nameof(NodeIdledV1), nameof(NodeIdleEndedV1) }));
    }

    [Test]
    public void A_node_that_is_not_up_is_never_idle()
    {
        _market.Send("register-node");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Is.Empty, "never heard");

        _market.Send("mark-node-up");
        _market.Send("mark-node-lost");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Is.Empty, "lost");

        _market.Send("mark-node-up");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Has.Count.EqualTo(1), "up again, it is");
    }

    [Test]
    public void A_closed_or_a_retired_node_is_never_idle()
    {
        OpenAndUp();
        _market.Send("close-node");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Is.Empty, "closed: no order is placed on it, so it waits for none");

        _market.Send("open-node");
        _market.Send("retire-node");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Is.Empty, "retired");

        var registered = new MarketHarness();
        registered.NodeUp();
        registered.Send("close-node");
        registered.Send("mark-node-idle");
        Assert.That(registered.NodeEvents.OfType<NodeIdledV1>(), Is.Empty, "a registered node closed");
    }

    [Test]
    public void A_node_onboarding_or_onboarded_and_not_opened_is_never_idle()
    {
        _market.Send("onboard-node");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Is.Empty, "onboarding");

        _market.Send("claim-onboarding");
        _market.Send("mark-node-up");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Is.Empty, "onboarded and up, but not open to orders yet");

        _market.Send("open-node");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Has.Count.EqualTo(1), "opened, it is");
    }

    [Test]
    public void A_node_that_holds_no_key_is_never_idle()
    {
        _market.NodeUp();
        _market.Send("revoke-node-key");
        _market.Send("mark-node-idle");
        Assert.That(Idled, Is.Empty);
    }

    [Test]
    public void A_stretch_said_to_start_after_the_command_applies_tells_nothing()
    {
        OpenAndUp();
        _market.Send("mark-node-idle", SinceOf(_market.Now.AddSeconds(1)));
        Assert.That(Idled, Is.Empty, "a stretch cannot start in the future");

        _market.Send("mark-node-idle", SinceOf(_market.Now));
        Assert.That(Idled.Single().Since, Is.EqualTo(_market.Now), "one that starts as the command applies is told");
    }

    [Test]
    public void A_since_the_schema_refuses_never_reaches_the_node()
    {
        OpenAndUp();
        Assert.Throws<ArgumentException>(() => _market.Send("mark-node-idle", new Dictionary<string, dynamic?> { ["Since"] = null }));
        Assert.Throws<ArgumentException>(() => _market.Send("mark-node-idle", new Dictionary<string, dynamic?> { ["Since"] = "yesterday" }));
        Assert.Throws<ArgumentException>(() => _market.Send("mark-node-active", new Dictionary<string, dynamic?> { ["Since"] = Since.ToString("O") }));
        Assert.That(Idled, Is.Empty);
    }

    [Test]
    public void Closing_the_node_ends_the_stretch_with_no_event_and_the_next_idle_is_told_again()
    {
        OpenAndUp();
        _market.Send("mark-node-idle");
        _market.Send("close-node");
        _market.Send("mark-node-active");
        _market.Send("open-node");
        _market.Send("mark-node-active");
        Assert.That(Ended, Is.Empty, "the stretch ended with the close: nothing is left to end");

        _market.Send("mark-node-idle");
        Assert.That(Idled, Has.Count.EqualTo(1), "the stretch that ended, named again: nothing");
        _market.Advance(TimeSpan.FromMinutes(40));
        _market.Send("mark-node-idle", SinceOf(_market.Now.AddMinutes(-30)));
        Assert.That(_market.NodeEvents.Skip(4).Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(NodeIdledV1), nameof(NodeClosedV1), nameof(NodeOpenedV1), nameof(NodeIdledV1) }));
    }

    [Test]
    public void Losing_the_node_ends_the_stretch_with_no_event_and_the_next_idle_is_told_again()
    {
        OpenAndUp();
        _market.Send("mark-node-idle");
        _market.Send("mark-node-lost");
        _market.Send("mark-node-active");
        _market.Send("mark-node-up");
        _market.Send("mark-node-active");
        Assert.That(Ended, Is.Empty, "the stretch ended when the node was lost");

        _market.Send("mark-node-idle");
        Assert.That(Idled, Has.Count.EqualTo(1), "the stretch that ended, named again: nothing");
        _market.Advance(TimeSpan.FromMinutes(40));
        _market.Send("mark-node-idle", SinceOf(_market.Now.AddMinutes(-30)));
        Assert.That(_market.NodeEvents.Skip(4).Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(NodeIdledV1), nameof(NodeStateChangedV1), nameof(NodeStateChangedV1), nameof(NodeIdledV1) }));
    }

    [Test]
    public void Retiring_the_node_ends_the_stretch_with_no_event()
    {
        OpenAndUp();
        _market.Send("mark-node-idle");
        _market.Send("retire-node");
        _market.Send("mark-node-active");
        _market.Send("mark-node-idle");
        Assert.That(_market.NodeEvents.Skip(4).Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(NodeIdledV1), nameof(NodeRetiredV1) }));
    }
}
