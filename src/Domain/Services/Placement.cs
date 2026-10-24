using System.Text.Json.Nodes;

namespace Domain.Services;

/// <summary>
/// What placement reads of a node's reported devices (best-peer's get-hardware-state shape): whether a device meets an order's
/// floors, and the part of a report that placement depends on, so a report that changes only temperatures records nothing new.
/// </summary>
public static class Placement
{
    public static string? Text(JsonObject o, string name) => o[name] is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;

    public static long TotalMemory(JsonObject device) =>
        device["memory"] is JsonObject m && m["total_bytes"] is JsonValue t && t.TryGetValue<long>(out var bytes) ? bytes : 0;

    public static bool IsBusy(JsonObject device) => device["availability"] is JsonObject a && Text(a, "state") == "busy";

    /// <summary>
    /// Whether a reported device meets the floors it can be held to: its memory, and the compute API at the order's version or
    /// newer. The host's memory and disk are not in a device's readings, so they are not checked here.
    /// </summary>
    public static bool Fits(JsonObject device, long memoryBytes, string computeApi, string? computeVersion)
    {
        if (TotalMemory(device) < memoryBytes) return false;
        if (device["compute"] is not JsonArray apis) return false;
        return apis.OfType<JsonObject>().Any(c =>
            string.Equals(Text(c, "api"), computeApi, StringComparison.OrdinalIgnoreCase)
            && VersionAtLeast(Text(c, "version"), computeVersion));
    }

    /// <summary>Dotted numbers compared part by part: 13.0 is at least 12.8, 12 is not; an order that names no version takes any; a device that names none meets only that.</summary>
    public static bool VersionAtLeast(string? offered, string? wanted)
    {
        if (string.IsNullOrWhiteSpace(wanted)) return true;
        if (string.IsNullOrWhiteSpace(offered)) return false;
        var have = offered.Split('.').Select(p => int.TryParse(p, out var n) ? n : -1).ToArray();
        var need = wanted.Split('.').Select(p => int.TryParse(p, out var n) ? n : -1).ToArray();
        if (have.Any(n => n < 0) || need.Any(n => n < 0)) return false;
        for (var i = 0; i < Math.Max(have.Length, need.Length); i++)
        {
            var h = i < have.Length ? have[i] : 0;
            var n = i < need.Length ? need[i] : 0;
            if (h != n) return h > n;
        }
        return true;
    }

    /// <summary>The driver and, per device, its id, total memory, compute and availability: what placement reads, in the order reported.</summary>
    public static string Capability(string? driver, JsonArray devices) =>
        string.Join('|', new[] { driver ?? string.Empty }.Concat(devices.OfType<JsonObject>().Select(d =>
            $"{Text(d, "id")};{TotalMemory(d)};{(d["compute"] as JsonArray)?.ToJsonString()};{(IsBusy(d) ? "busy" : "free")}")));
}
