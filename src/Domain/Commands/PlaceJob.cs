using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager places a queued order on a free device of a node it found fit: the order's id and account, the node (its id, its name, its operator's account) and the device.</summary>
public class PlaceJob : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string NodeId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public string NodeTenantId { get; set; } = string.Empty;
    public string Device { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
