using System.Text.Json.Nodes;

namespace Domain.Services;

/// <summary>How the market reads a field of a node's fact (a CloudEvent, windlet-node's shape).</summary>
public static class Facts
{
    public static string? Text(JsonObject o, string name) => o[name] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;
}
