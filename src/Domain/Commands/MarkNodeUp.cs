using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager heard a node that is not up (its readings are recent): it is up.</summary>
public class MarkNodeUp : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
