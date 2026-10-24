using Domain.Events;
using Domain.Services;
using Tests.Fakes;

namespace Tests;

/// <summary>
/// A node through the Worker with the in-memory repository: registered, re-keyed, revoked, up and lost as the market's process
/// manager finds it. Assertions read the EVENTS the repository stored.
/// </summary>
public class HostingTests
{
    private static readonly string NewKey = new('2', 64);
    private MarketHarness _market = null!;

    [SetUp]
    public void Setup() => _market = new MarketHarness();

    [Test]
    public void A_node_is_registered_under_its_account_and_name_with_its_keys_hash()
    {
        _market.Send("register-node");

        var registered = _market.NodeEvents.Single() as NodeRegisteredV1;
        Assert.That(registered, Is.Not.Null);
        Assert.That((registered!.TenantId, registered.Name, registered.KeyHash), Is.EqualTo((MarketHarness.Host, "lab-a", new string('1', 64))));
        Assert.That(MarketHarness.NodeId, Is.EqualTo(NodeIds.Of("acct-host", "lab-a")).And.Not.EqualTo(NodeIds.Of("acct-other", "lab-a")), "a name is one account's");
    }

    [Test]
    public void Registering_the_name_again_replaces_the_key_and_a_redelivery_never_brings_an_old_one_back()
    {
        _market.Send("register-node");
        _market.Send("register-node", new Dictionary<string, dynamic?> { ["KeyHash"] = NewKey });
        _market.Send("register-node");
        Assert.That(_market.NodeEvents.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(NodeRegisteredV1), nameof(NodeKeyReplacedV1) }));
        Assert.That(((NodeKeyReplacedV1)_market.NodeEvents[1]).KeyHash, Is.EqualTo(NewKey));
    }

    [Test]
    public void A_node_heard_is_up_once_and_its_state_is_on_its_own_stream()
    {
        _market.NodeUp();
        _market.Send("mark-node-up");

        var up = _market.NodeEvents.OfType<NodeStateChangedV1>().Single();
        Assert.That((up.State, up.ChangedAt), Is.EqualTo(("up", _market.Now)), "a node up already is not news");
        Assert.That((up.Metadata["$correlationId"], up.Metadata["tenant-id"]), Is.EqualTo((MarketHarness.NodeId, MarketHarness.Host)));
    }

    [Test]
    public void A_node_that_holds_no_key_is_not_brought_up_until_its_name_is_registered_again()
    {
        _market.Send("register-node");
        _market.Send("revoke-node-key");
        _market.Send("revoke-node-key");
        Assert.That(_market.NodeEvents.OfType<NodeKeyRevokedV1>().ToList(), Has.Count.EqualTo(1));

        _market.Send("mark-node-up");
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>(), Is.Empty, "no key, not up");

        _market.Send("register-node", new Dictionary<string, dynamic?> { ["KeyHash"] = NewKey });
        _market.Send("mark-node-up");
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Single().State, Is.EqualTo("up"));
    }

    [Test]
    public void A_node_is_lost_only_when_up_and_comes_back_up_when_heard_again()
    {
        _market.Send("register-node");
        _market.Send("mark-node-lost");
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>(), Is.Empty, "never up, never lost");

        _market.Send("mark-node-up");
        _market.Advance(TimeSpan.FromSeconds(91));
        _market.Send("mark-node-lost");
        _market.Send("mark-node-lost");
        _market.Advance(TimeSpan.FromSeconds(5));
        _market.Send("mark-node-up");
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Select(e => e.State), Is.EqualTo(new[] { "up", "lost", "up" }));
    }

    [Test]
    public void The_readings_a_node_recorded_before_they_left_the_stream_still_replay()
    {
        _market.Send("register-node");
        _market.Store.EventStore[MarketHarness.NodeId].Add(new NodeReadingsReportedV1("580.1", "[]", _market.Now,
            new Dictionary<string, string> { ["$correlationId"] = MarketHarness.NodeId, ["tenant-id"] = MarketHarness.Host }));
        _market.Send("mark-node-up");
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Single().State, Is.EqualTo("up"));
    }

    [Test]
    public void A_state_change_or_a_revoke_for_a_node_never_registered_records_nothing()
    {
        _market.Send("mark-node-up");
        _market.Send("mark-node-lost");
        _market.Send("revoke-node-key");
        _market.Fact("JobStarted", "f-x");
        Assert.That(_market.Store.EventStore, Is.Empty);
    }
}
