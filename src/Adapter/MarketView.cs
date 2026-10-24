using System.Text.Json.Nodes;
using Domain.Aggregates;
using Domain.Events;
using Evento;

namespace Adapter;

/// <summary>
/// What the market's clock reads: every order and node, folded from the market's own events in the order they were saved. It holds
/// nothing the store does not: the host rebuilds it from the store on start, and the repository applies every event saved after
/// (<see cref="ObservedRepository"/>). Only when a node was last heard is the process's own: a report is not a fact, so after a
/// restart every node counts as heard at the start, and one silent past the bound from then is lost.
/// </summary>
public sealed class MarketView
{
    public sealed class OrderState
    {
        public required string Id { get; init; }
        public required string TenantId { get; init; }
        public long MemoryBytes { get; init; }
        public string ComputeApi { get; init; } = string.Empty;
        public string? ComputeVersion { get; init; }
        public int? DeadlineSeconds { get; init; }
        public DateTime QueuedAt { get; init; }
        public string Phase { get; set; } = Ordering.Queued;
        public string? NodeId { get; set; }
        public string? Device { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? StoppingSince { get; set; }
        public string? StoppingReason { get; set; }
        public bool IsLive => Phase != Ordering.Ended;
    }

    public sealed class NodeState
    {
        public required string Id { get; init; }
        public required string TenantId { get; init; }
        public required string Name { get; init; }
        public bool HoldsKey { get; set; }
        public string State { get; set; } = string.Empty;
        public JsonArray Devices { get; set; } = [];
    }

    private readonly List<OrderState> _orders = [];
    private readonly Dictionary<string, OrderState> _ordersById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NodeState> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _heard = new(StringComparer.Ordinal);

    /// <summary>The orders in the order they were taken.</summary>
    public IReadOnlyList<OrderState> Orders => _orders;
    public IEnumerable<NodeState> Nodes => _nodes.Values;
    public OrderState? Order(string id) => _ordersById.GetValueOrDefault(id);
    public NodeState? Node(string id) => _nodes.GetValueOrDefault(id);

    /// <summary>The node was heard from (a report, a fact) at <paramref name="at"/>.</summary>
    public void Heard(string nodeId, DateTime at) => _heard[nodeId] = at;
    public DateTime? LastHeard(string nodeId) => _heard.TryGetValue(nodeId, out var at) ? at : null;

    /// <summary>An order or a node whose stream the store no longer holds.</summary>
    public void Forget(string aggregateId)
    {
        if (_ordersById.Remove(aggregateId, out var order)) _orders.Remove(order);
        _nodes.Remove(aggregateId);
        _heard.Remove(aggregateId);
    }

    /// <summary>Folds one event saved on the stream of <paramref name="aggregateId"/>.</summary>
    public void Apply(string aggregateId, Event evt)
    {
        switch (evt)
        {
            case JobQueuedV1 e when !_ordersById.ContainsKey(aggregateId):
                var order = new OrderState
                {
                    Id = aggregateId, TenantId = e.TenantId, MemoryBytes = e.MemoryBytes, ComputeApi = e.ComputeApi, ComputeVersion = e.ComputeVersion,
                    DeadlineSeconds = e.DeadlineSeconds, QueuedAt = e.QueuedAt
                };
                _orders.Add(order);
                _ordersById[aggregateId] = order;
                break;
            case JobPlacedV1 e when Order(aggregateId) is { } o:
                o.NodeId = e.NodeId;
                o.Device = e.Device;
                break;
            case JobStoppingV1 e when Order(aggregateId) is { } o:
                o.StoppingSince = e.AskedAt;
                o.StoppingReason = e.Reason;
                break;
            case NodeFactReportedV1 e when Order(aggregateId) is { } o:
                o.Phase = Ordering.PhaseAfter(o.Phase, e.FactType);
                if (e.FactType == "JobStarted") o.StartedAt ??= e.ReportedAt;
                break;
            case JobFailedV1 when Order(aggregateId) is { } o:
                o.Phase = Ordering.Ended;
                break;
            case JobStoppedV1 when Order(aggregateId) is { } o:
                o.Phase = Ordering.Ended;
                break;
            case NodeRegisteredV1 e when !_nodes.ContainsKey(aggregateId):
                _nodes[aggregateId] = new NodeState { Id = aggregateId, TenantId = e.TenantId, Name = e.Name, HoldsKey = true };
                break;
            case NodeKeyReplacedV1 when Node(aggregateId) is { } n:
                n.HoldsKey = true;
                break;
            case NodeKeyRevokedV1 when Node(aggregateId) is { } n:
                n.HoldsKey = false;
                break;
            case NodeReadingsReportedV1 e when Node(aggregateId) is { } n:
                n.Devices = JsonNode.Parse(e.Devices) as JsonArray ?? [];
                break;
            case NodeStateChangedV1 e when Node(aggregateId) is { } n:
                n.State = e.State;
                break;
        }
    }
}
