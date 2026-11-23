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
    public void A_setting_is_recorded_on_the_nodes_stream_once_and_a_null_puts_it_back()
    {
        _market.Send("register-node");
        _market.Send("set-node-setting");
        _market.Send("set-node-setting");
        _market.Send("set-node-setting", new Dictionary<string, dynamic?> { ["Value"] = null });
        _market.Send("set-node-setting", new Dictionary<string, dynamic?> { ["Value"] = null });
        var set = _market.NodeEvents.OfType<NodeSettingSetV1>().ToList();
        Assert.That(set.Select(e => (e.Name, e.Value)), Is.EqualTo(new (string, long?)[] { ("image_bound_bytes", 42949672960L), ("image_bound_bytes", null) }), "the value it holds already records nothing");
        Assert.That((set[0].Metadata["$correlationId"], set[0].Metadata["tenant-id"]), Is.EqualTo((MarketHarness.NodeId, MarketHarness.Host)));
    }

    [Test]
    public void Each_setting_is_held_on_its_own_and_a_replay_remembers_them()
    {
        _market.Send("register-node");
        _market.Send("set-node-setting");
        _market.Send("set-node-setting", new Dictionary<string, dynamic?> { ["Name"] = "cpus", ["Value"] = 4L });
        _market.Send("set-node-setting");
        Assert.That(_market.NodeEvents.OfType<NodeSettingSetV1>().Select(e => e.Name), Is.EqualTo(new[] { "image_bound_bytes", "cpus" }));
    }

    [Test]
    public void A_redelivered_command_never_brings_back_a_value_replaced_since()
    {
        _market.Send("register-node");
        var first = _market.Now;
        _market.Send("set-node-setting", new Dictionary<string, dynamic?> { ["Name"] = "cpus", ["Value"] = 4L });
        _market.Advance(TimeSpan.FromMinutes(1));
        var second = _market.Now;
        _market.Send("set-node-setting", new Dictionary<string, dynamic?> { ["Name"] = "cpus", ["Value"] = 8L });
        _market.Now = first;
        _market.Send("set-node-setting", new Dictionary<string, dynamic?> { ["Name"] = "cpus", ["Value"] = 4L });
        _market.Now = second;
        _market.Send("set-node-setting", new Dictionary<string, dynamic?> { ["Name"] = "cpus", ["Value"] = 8L });
        Assert.That(_market.NodeEvents.OfType<NodeSettingSetV1>().Select(e => e.Value), Is.EqualTo(new long?[] { 4L, 8L }), "the older command is a redelivery, the newer one holds already");
        _market.Advance(TimeSpan.FromMinutes(1));
        _market.Send("set-node-setting", new Dictionary<string, dynamic?> { ["Name"] = "cpus", ["Value"] = 4L });
        Assert.That(_market.NodeEvents.OfType<NodeSettingSetV1>().Select(e => e.Value), Is.EqualTo(new long?[] { 4L, 8L, 4L }), "the account going back to it later is a change");
    }

    [Test]
    public void No_setting_is_recorded_on_a_node_that_does_not_exist_or_is_retired()
    {
        _market.Send("set-node-setting");
        Assert.That(_market.Store.EventStore, Is.Empty, "no node, nothing to set");
        _market.Send("register-node");
        _market.Send("retire-node");
        _market.Send("set-node-setting");
        Assert.That(_market.NodeEvents.OfType<NodeSettingSetV1>(), Is.Empty);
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

    private static readonly string OtherToken = new('4', 64);

    private void Onboarded()
    {
        _market.Send("onboard-node");
        _market.Send("claim-onboarding");
    }

    [Test]
    public void A_node_of_an_account_opens_with_its_claim_and_only_once()
    {
        var opens = new Dictionary<string, dynamic?> { ["Opens"] = true };
        _market.Send("onboard-node");

        _market.Send("claim-onboarding", opens);
        _market.Send("claim-onboarding", opens);

        Assert.That(_market.NodeEvents.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(NodeOnboardingStartedV1), nameof(NodeOnboardedV1), nameof(NodeOpenedV1) }));
        Assert.That(((NodeOpenedV1)_market.NodeEvents[2]).Metadata["$correlationId"], Is.EqualTo(MarketHarness.NodeId));
    }

    [Test]
    public void A_node_of_the_fleet_waits_for_open_node_after_its_claim()
    {
        _market.Send("onboard-node");

        _market.Send("claim-onboarding");

        Assert.That(_market.NodeEvents.OfType<NodeOpenedV1>(), Is.Empty);
    }

    [Test]
    public void A_claim_that_is_refused_opens_nothing()
    {
        _market.Send("onboard-node");

        _market.Send("claim-onboarding", new Dictionary<string, dynamic?> { ["TokenHash"] = OtherToken, ["Opens"] = true });

        Assert.That(_market.NodeEvents.OfType<NodeOpenedV1>(), Is.Empty);
    }

    [Test]
    public void A_node_is_onboarded_with_its_tokens_hash_and_claimed_once_with_the_hash_of_the_key_its_machine_made()
    {
        _market.Send("onboard-node");
        _market.Send("claim-onboarding");
        _market.Send("claim-onboarding");
        _market.Send("claim-onboarding", new Dictionary<string, dynamic?> { ["KeyHash"] = NewKey });

        Assert.That(_market.NodeEvents.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(NodeOnboardingStartedV1), nameof(NodeOnboardedV1) }), "a token works once");
        var started = (NodeOnboardingStartedV1)_market.NodeEvents[0];
        Assert.That((started.TenantId, started.Name, started.TokenHash, started.ExpiresAt, started.StartedAt),
            Is.EqualTo((MarketHarness.Host, "lab-a", new string('3', 64), new DateTime(2026, 10, 24, 10, 0, 0, DateTimeKind.Utc), _market.Now)));
        Assert.That(started.Metadata["$correlationId"], Is.EqualTo(MarketHarness.NodeId));
        Assert.That(((NodeOnboardedV1)_market.NodeEvents[1]).KeyHash, Is.EqualTo(new string('1', 64)));

        _market.Send("mark-node-up");
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>().Single().State, Is.EqualTo("up"), "the key it made opens it");
    }

    [Test]
    public void A_claim_with_another_token_or_past_the_expiry_onboards_nothing()
    {
        _market.Send("onboard-node");
        _market.Send("claim-onboarding", new Dictionary<string, dynamic?> { ["TokenHash"] = OtherToken });
        _market.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        _market.Send("claim-onboarding");
        Assert.That(_market.NodeEvents.OfType<NodeOnboardedV1>(), Is.Empty);
        _market.Send("mark-node-up");
        Assert.That(_market.NodeEvents.OfType<NodeStateChangedV1>(), Is.Empty, "a node onboarding holds no key");
    }

    [Test]
    public void Onboarding_again_while_onboarding_replaces_the_token_and_the_old_one_stops_working()
    {
        _market.Send("onboard-node");
        _market.Send("onboard-node");
        _market.Send("onboard-node", new Dictionary<string, dynamic?> { ["TokenHash"] = OtherToken, ["ExpiresAt"] = "2026-10-24T11:00:00.000Z" });
        _market.Send("onboard-node");
        _market.Send("claim-onboarding");
        Assert.That(_market.NodeEvents.OfType<NodeOnboardedV1>(), Is.Empty, "the token replaced");
        _market.Send("claim-onboarding", new Dictionary<string, dynamic?> { ["TokenHash"] = OtherToken });
        Assert.That(_market.NodeEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(NodeOnboardingStartedV1), nameof(NodeOnboardingStartedV1), nameof(NodeOnboardedV1) }), "a token the node was given, sent again, is a redelivery, the replaced one too");
    }

    [Test]
    public void A_node_past_onboarding_or_registered_on_an_account_is_never_onboarded_and_a_token_already_expired_starts_nothing()
    {
        Onboarded();
        _market.Send("onboard-node", new Dictionary<string, dynamic?> { ["TokenHash"] = OtherToken });
        Assert.That(_market.NodeEvents.OfType<NodeOnboardingStartedV1>().ToList(), Has.Count.EqualTo(1));

        var registered = new MarketHarness();
        registered.Send("register-node");
        registered.Send("onboard-node");
        Assert.That(registered.NodeEvents.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(NodeRegisteredV1) }));

        var late = new MarketHarness();
        late.Send("onboard-node", new Dictionary<string, dynamic?> { ["ExpiresAt"] = "2026-10-24T09:00:00.000Z" });
        Assert.That(late.Store.EventStore, Is.Empty);
    }

    [Test]
    public void An_onboarded_node_is_opened_closed_and_opened_again_and_a_registration_never_keys_it()
    {
        _market.Send("open-node");
        Assert.That(_market.Store.EventStore, Is.Empty, "no node, nothing to open");
        _market.Send("onboard-node");
        _market.Send("open-node");
        Assert.That(_market.NodeEvents.OfType<NodeOpenedV1>(), Is.Empty, "a node onboarding is not opened");

        _market.Send("claim-onboarding");
        _market.Send("open-node");
        _market.Send("open-node");
        _market.Send("close-node");
        _market.Send("close-node");
        _market.Send("open-node");
        _market.Send("register-node", new Dictionary<string, dynamic?> { ["KeyHash"] = NewKey });
        Assert.That(_market.NodeEvents.Skip(2).Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(NodeOpenedV1), nameof(NodeClosedV1), nameof(NodeOpenedV1) }));
    }

    [Test]
    public void A_node_registered_on_an_account_is_closed_and_reopened_and_still_takes_a_new_key()
    {
        _market.Send("register-node");
        _market.Send("close-node");
        _market.Send("open-node");
        _market.Send("register-node", new Dictionary<string, dynamic?> { ["KeyHash"] = NewKey });
        Assert.That(_market.NodeEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(NodeRegisteredV1), nameof(NodeClosedV1), nameof(NodeOpenedV1), nameof(NodeKeyReplacedV1) }));
    }

    [Test]
    public void A_retired_node_holds_no_key_and_nothing_brings_it_back()
    {
        Onboarded();
        _market.Send("open-node");
        _market.Send("retire-node");
        _market.Send("retire-node");
        _market.Send("open-node");
        _market.Send("mark-node-up");
        _market.Send("onboard-node", new Dictionary<string, dynamic?> { ["TokenHash"] = OtherToken });
        Assert.That(_market.NodeEvents.Select(e => e.GetType().Name),
            Is.EqualTo(new[] { nameof(NodeOnboardingStartedV1), nameof(NodeOnboardedV1), nameof(NodeOpenedV1), nameof(NodeRetiredV1) }));

        var registered = new MarketHarness();
        registered.Send("register-node");
        registered.Send("retire-node");
        registered.Send("register-node", new Dictionary<string, dynamic?> { ["KeyHash"] = NewKey });
        registered.Send("mark-node-up");
        Assert.That(registered.NodeEvents.Select(e => e.GetType().Name), Is.EqualTo(new[] { nameof(NodeRegisteredV1), nameof(NodeRetiredV1) }));
    }

    [Test]
    public void A_state_change_or_a_revoke_for_a_node_never_registered_records_nothing()
    {
        _market.Send("mark-node-up");
        _market.Send("mark-node-lost");
        _market.Send("mark-node-idle");
        _market.Send("mark-node-active");
        _market.Send("revoke-node-key");
        _market.Send("claim-onboarding");
        _market.Send("close-node");
        _market.Send("retire-node");
        _market.Fact("JobStarted", "f-x");
        Assert.That(_market.Store.EventStore, Is.Empty);
    }
}
