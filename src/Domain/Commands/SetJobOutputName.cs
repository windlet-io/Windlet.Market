using Evento;

namespace Domain.Commands;

public class SetJobOutputName : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string? Name { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
