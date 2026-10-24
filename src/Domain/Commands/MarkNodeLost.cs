using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager found a node that is up silent past the bound: it is lost.</summary>
public class MarkNodeLost : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
