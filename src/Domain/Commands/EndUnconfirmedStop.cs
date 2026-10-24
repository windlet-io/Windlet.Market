using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager ends an order whose node did not confirm a stop within the grace.</summary>
public class EndUnconfirmedStop : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
