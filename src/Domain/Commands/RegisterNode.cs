using Evento;

namespace Domain.Commands;

/// <summary>The person registers a machine as a node of their account; the edge minted the node's key, answered it once, and sends its hash.</summary>
public class RegisterNode : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
