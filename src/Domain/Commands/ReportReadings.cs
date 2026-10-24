using System.Text.Json.Nodes;
using Evento;

namespace Domain.Commands;

/// <summary>A node's snapshot of itself, sent with its key every few seconds: its driver and its devices, best-peer's shape, verbatim.</summary>
public class ReportReadings : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public string? Driver { get; set; }
    public JsonArray? Devices { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
