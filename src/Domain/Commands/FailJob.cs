using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager ends a live order as failed, for one of the market's reasons (<see cref="Aggregates.Ordering.Why"/>).</summary>
public class FailJob : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Why { get; set; } = string.Empty;
    /// <summary>The node it was placed on when the process manager decided, for node-lost and inputs-not-fetched: a decision about another node than the order's now is stale.</summary>
    public string? NodeId { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
