using Evento;

namespace Domain.Commands;

/// <summary>The node's account sets one of its node's settings; a null value puts it back to the machine's own.</summary>
public class SetNodeSetting : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public long? Value { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
