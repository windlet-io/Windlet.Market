namespace Domain.Events;

/// <summary>
/// The node's driver and devices as it reported them, windlet-node's shape verbatim. No longer raised (a node's readings are
/// Windlet.Telemetry's, never an event); kept so the streams that hold it still replay, where it changes nothing.
/// </summary>
public class NodeReadingsReportedV1 : Evento.Event
{
    public NodeReadingsReportedV1(string? driver, string devices, DateTime observedAt, IDictionary<string, string> metadata)
    {
        Driver = driver;
        Devices = devices;
        ObservedAt = observedAt;
        Metadata = metadata;
    }

    public string? Driver { get; }
    /// <summary>The devices as a JSON array.</summary>
    public string Devices { get; }
    public DateTime ObservedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
