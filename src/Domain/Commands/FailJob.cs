using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager ends a live order as failed, for one of the market's reasons (<see cref="Aggregates.Ordering.Why"/>).</summary>
public class FailJob : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Why { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
