using Evento;

namespace Domain.Commands;

/// <summary>An administrator, or an account's owner, admin or their agent, retires the node.</summary>
public class RetireNode : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
