namespace Domain.Events;

/// <summary>
/// The node's driver and devices as it reported them, best-peer's shape verbatim: recorded when what placement reads changes (a
/// device, its memory, its compute, its availability, the driver) and otherwise at most once a bound, never on every report.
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
