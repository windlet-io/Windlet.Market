using System.Text.Json.Nodes;
using Domain.Aggregates;
using Domain.Services;
using Evento;
using Microsoft.Extensions.Logging;

namespace Adapter;

/// <summary>The bounds the market's clock keeps. Defaults are production; tests pin them.</summary>
public class ClockOptions
{
    public TimeSpan NodeSilence { get; set; } = TimeSpan.FromSeconds(90);
    public TimeSpan StopGrace { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan QueueWait { get; set; } = TimeSpan.FromSeconds(900);

    public static ClockOptions From(Settings settings) => new()
    {
        NodeSilence = TimeSpan.FromSeconds(Math.Max(1, settings.NodeSilenceSeconds)),
        StopGrace = TimeSpan.FromSeconds(Math.Max(1, settings.StopGraceSeconds)),
        QueueWait = TimeSpan.FromSeconds(Math.Max(1, settings.QueueWaitSeconds))
    };
}

/// <summary>
/// The market's clock, one process: on every tick it loses the nodes silent past the bound (failing what ran on them), places the
/// queued orders on free devices of nodes that are up, hold a key and meet the floors, fails an order no node took before its
/// deadline, asks a node to stop a job past its deadline, and ends a stop its node never confirmed. It reads the view and writes
/// through the aggregates, so every decision is a fact on an order's or a node's stream. Nothing is simulated: with no node, an
/// order waits and then fails with its reason. One host runs it (the deployment runs one replica), so no two clocks place twice.
/// </summary>
public sealed class MarketClock(IDomainRepository repository, MarketView view, ClockOptions options, DateTime startedAt, ILogger logger)
{
    public const string NodeLost = "the node that ran it was lost";
    public const string NoNodeInTime = "no node could take it before its deadline";
    public const string PastDeadline = "past its deadline_seconds";

    /// <summary>One look at the orders and the nodes, at <paramref name="now"/>.</summary>
    public void Tick(DateTime now)
    {
        LoseSilentNodes(now);
        PlaceQueued(now);
        StopOverdue(now);
    }

    private void LoseSilentNodes(DateTime now)
    {
        foreach (var node in view.Nodes.Where(n => n.State == Hosting.Up && now - (view.LastHeard(n.Id) ?? startedAt) > options.NodeSilence).ToList())
        {
            if (Load<Hosting>(node.Id) is { } hosting)
            {
                hosting.MarkLost(now);
                Save(hosting);
            }
            logger.LogInformation("Node {Node} of {Tenant} lost: silent past {Bound}", node.Name, node.TenantId, options.NodeSilence);
        }
        // Keyed on what is live, not on the moment a node is lost: an order the tick that lost its node could not fail (a store
        // hiccup, a restart between the two saves) fails on the next one.
        foreach (var order in view.Orders.Where(o => o.IsLive && o.NodeId is { } id && view.Node(id)?.State != Hosting.Up).ToList())
            Change(order.Id, o => o.Fail(NodeLost, now));
    }

    private void PlaceQueued(DateTime now)
    {
        foreach (var order in view.Orders.Where(o => o.IsLive && o.NodeId is null).ToList())
        {
            if (FreeDevice(order) is { } free)
            {
                Change(order.Id, o => o.Place(free.Node.Id, free.Node.Name, free.Node.TenantId, free.Device, now));
                logger.LogInformation("Order {Order} placed on node {Node} of {Tenant}, device {Device}", order.Id, free.Node.Name, free.Node.TenantId, free.Device);
                continue;
            }
            var wait = order.DeadlineSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : options.QueueWait;
            if (now - order.QueuedAt >= wait)
                Change(order.Id, o => o.Fail(NoNodeInTime, now));
        }
    }

    /// <summary>A node that is up and holds a key, with a device that meets the order's floors, is not busy and runs no live order.</summary>
    private (MarketView.NodeState Node, string Device)? FreeDevice(MarketView.OrderState order)
    {
        foreach (var node in view.Nodes.Where(n => n.State == Hosting.Up && n.HoldsKey))
            foreach (var device in node.Devices.OfType<JsonObject>())
            {
                var id = Placement.Text(device, "id");
                if (id is null || Placement.IsBusy(device) || !Placement.Fits(device, order.MemoryBytes, order.ComputeApi, order.ComputeVersion)) continue;
                if (view.Orders.Any(o => o.IsLive && o.NodeId == node.Id && o.Device == id)) continue;
                return (node, id);
            }
        return null;
    }

    private void StopOverdue(DateTime now)
    {
        foreach (var order in view.Orders.Where(o => o.IsLive && o.NodeId is not null).ToList())
        {
            if (order.StoppingSince is { } since)
            {
                if (now - since > options.StopGrace)
                    Change(order.Id, o => o.Stop($"{order.StoppingReason}; the node did not confirm in time", now));
            }
            else if (order.StartedAt is { } started && order.DeadlineSeconds is { } deadline && now - started > TimeSpan.FromSeconds(deadline))
                Change(order.Id, o => o.AskToStop(PastDeadline, now));
        }
    }

    private void Change(string orderId, Action<Ordering> decide)
    {
        if (Load<Ordering>(orderId) is not { } ordering) return;
        decide(ordering);
        Save(ordering);
    }

    /// <summary>
    /// The aggregate to decide on, or null when its stream is gone from the store (deleted: an account forgotten, a testbed run
    /// cleaned up): it leaves the view, so no tick decides on it again and no order is placed on a node that is not there.
    /// </summary>
    private T? Load<T>(string id) where T : class, IAggregate, new()
    {
        try
        {
            return repository.GetById<T>(id);
        }
        catch (AggregateNotFoundException)
        {
            view.Forget(id);
            logger.LogWarning("{Kind} {Id} is gone from the store: the market forgets it", typeof(T).Name, id);
            return null;
        }
    }

    private void Save(IAggregate aggregate)
    {
        if (aggregate.UncommitedEvents().Any()) repository.Save(aggregate);
    }
}
