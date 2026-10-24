using System.Text.Json;
using Evento;

namespace Adapter;

/// <summary>
/// The market's events as the store keeps them: the stream <c>&lt;category&gt;-&lt;aggregate&gt;-&lt;id&gt;</c>, the event's type as its
/// class name, its data as PascalCase JSON. The host reads them back on start to rebuild the clock's view.
/// </summary>
public static class StoredEvents
{
    private static readonly Dictionary<string, Type> Types = typeof(Domain.Events.JobQueuedV1).Assembly.GetTypes()
        .Where(t => t.IsClass && !t.IsAbstract && typeof(Event).IsAssignableFrom(t))
        .ToDictionary(t => t.Name, StringComparer.Ordinal);

    /// <summary>The aggregate's id in a market stream's name; null for a stream of another category.</summary>
    public static string? AggregateIdOf(string streamId, string category)
    {
        if (!streamId.StartsWith(category + "-", StringComparison.Ordinal)) return null;
        var parts = streamId.Split('-', 3);
        return parts.Length == 3 && parts[2].Length > 0 ? parts[2] : null;
    }

    /// <summary>The event, or null for a type the market does not write (the store's own, another component's).</summary>
    public static Event? Decode(string eventType, string json) =>
        Types.TryGetValue(eventType, out var type) ? (Event?)JsonSerializer.Deserialize(json, type) : null;
}
