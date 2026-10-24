using Microsoft.Extensions.Configuration;

namespace Adapter;

/// <summary>
/// What the host needs, from the environment or from the Development placeholders in appsettings.Development.json: never a
/// value committed for production. The keys are the environment variables' names.
/// </summary>
public class Settings
{
    [ConfigurationKeyName("EVENTSTORE_LINK")]
    public string EventStore_Link { get; set; } = string.Empty;
    [ConfigurationKeyName("EVENTSTORE_CERTIFICATE")]
    public string EventStore_Certificate { get; set; } = string.Empty;
    [ConfigurationKeyName("EVENTSTORE_CERTIFICATEPRIVATEKEY")]
    public string EventStore_CertificatePrivateKey { get; set; } = string.Empty;
    [ConfigurationKeyName("BUS_LINK")]
    public string BUS_LINK { get; set; } = string.Empty;
    [ConfigurationKeyName("QUEUE_NAME")]
    public string QueueName { get; set; } = "sbq-windlet-market";
    [ConfigurationKeyName("EVENT_CATEGORY")]
    public string EventCategory { get; set; } = "WindletMarket";
    [ConfigurationKeyName("CLOUD_REQUEST_SOURCE")]
    public string CloudRequestSource { get; set; } = "market";
    /// <summary>How often the market's clock looks at the orders and the nodes.</summary>
    [ConfigurationKeyName("TICK_MILLISECONDS")]
    public int TickMilliseconds { get; set; } = 1000;
    /// <summary>A node silent this long is lost, and the orders it ran fail.</summary>
    [ConfigurationKeyName("NODE_SILENCE_SECONDS")]
    public int NodeSilenceSeconds { get; set; } = 90;
    /// <summary>How long a node has to confirm a stop before the market ends the order itself.</summary>
    [ConfigurationKeyName("STOP_GRACE_SECONDS")]
    public int StopGraceSeconds { get; set; } = 30;
    /// <summary>How long an order that names no DeadlineSeconds waits for a node before it fails.</summary>
    [ConfigurationKeyName("QUEUE_WAIT_SECONDS")]
    public int QueueWaitSeconds { get; set; } = 900;
    /// <summary>A node's readings that change nothing placement reads are recorded at most this often.</summary>
    [ConfigurationKeyName("READINGS_RECORD_SECONDS")]
    public int ReadingsRecordSeconds { get; set; } = 60;
}
