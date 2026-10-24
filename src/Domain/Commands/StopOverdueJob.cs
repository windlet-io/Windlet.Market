using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager asks the node running an order past its deadline to stop it.</summary>
public class StopOverdueJob : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
