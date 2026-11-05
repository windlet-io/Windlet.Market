using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager places a queued order on a free device of a node it found fit: the order's id and account, the node (its id, its name, its operator's account), the device and, for an order by an offer or a filter, the accepted offer it sells as.</summary>
public class PlaceJob : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string NodeId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public string NodeTenantId { get; set; } = string.Empty;
    public string Device { get; set; } = string.Empty;
    /// <summary>For an order by an offer or a filter (spec#253): the accepted offer the device's name matched; null for an order by size.</summary>
    public string? Offer { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
