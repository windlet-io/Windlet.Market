using Evento;

namespace Domain.Commands;

/// <summary>An administrator opens the node to the market.</summary>
public class OpenNode : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
