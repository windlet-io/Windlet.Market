using Evento;

namespace Domain.Commands;

/// <summary>An administrator retires the node.</summary>
public class RetireNode : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
