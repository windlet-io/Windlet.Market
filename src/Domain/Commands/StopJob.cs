using Evento;

namespace Domain.Commands;

/// <summary>The ordering account stops one of its orders.</summary>
public class StopJob : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
