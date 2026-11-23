using Evento;

namespace Domain.Commands;

/// <summary>The market's process manager found a node open and up with nothing to run since <see cref="Since"/>, for longer than the platform allows: it is idle.</summary>
public class MarkNodeIdle : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public DateTime Since { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
