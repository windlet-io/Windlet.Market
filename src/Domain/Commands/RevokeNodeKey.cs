using Evento;

namespace Domain.Commands;

/// <summary>The person ends a node's key; the node stays registered.</summary>
public class RevokeNodeKey : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
