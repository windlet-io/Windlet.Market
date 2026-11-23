using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager placed an order on a node that was said idle: its idle stretch has ended.</summary>
public class MarkNodeActive : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
