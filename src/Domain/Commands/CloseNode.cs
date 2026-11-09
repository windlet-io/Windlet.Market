using Evento;

namespace Domain.Commands;

/// <summary>An administrator, or an account's owner, admin or their agent, closes the node to the market.</summary>
public class CloseNode : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
