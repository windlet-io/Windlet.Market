using System.Text.Json.Nodes;
using Evento;

namespace Domain.Commands;

/// <summary>A node's own events about the orders placed on it, verbatim CloudEvents, each with its own id and the node's own source.</summary>
public class ReportFacts : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public JsonArray? Facts { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
