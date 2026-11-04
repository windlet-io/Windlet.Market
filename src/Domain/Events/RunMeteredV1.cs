namespace Domain.Events;

/// <summary>
/// An order's end, metered (behavioralstate/spec#201, decision 16), in the same append as the end: the whole seconds it ran from
/// its start to its end on the platform's clock, the seconds billed, what ended it, its receipt's price and the amount billed in
/// whole millionths of its currency, rounded once. A job its node lost or failed for the node's own reason after its start bills
/// nothing (decision 14); an order that never started ran no seconds. The renter's bill and a host's earning read this one fact.
/// </summary>
public class RunMeteredV1 : Evento.Event
{
    /// <summary>The job's own end: it finished, or failed for its own reason; also an order that ended before it started.</summary>
    public const string Job = "job";
    /// <summary>The node's: lost, or failed or stopped for its own reason, after the start. Billed nothing.</summary>
    public const string Node = "node";
    /// <summary>Its client's: stopped by its client, or past the deadline its client set.</summary>
    public const string Client = "client";

    public RunMeteredV1(long seconds, long billedSeconds, string cause, decimal pricePerSecond, long amountMillionths, string currency, string? nodeId,
        DateTime? startedAt, DateTime endedAt, IDictionary<string, string> metadata)
    {
        Seconds = seconds;
        BilledSeconds = billedSeconds;
        Cause = cause;
        PricePerSecond = pricePerSecond;
        AmountMillionths = amountMillionths;
        Currency = currency;
        NodeId = nodeId;
        StartedAt = startedAt;
        EndedAt = endedAt;
        Metadata = metadata;
    }

    public long Seconds { get; }
    public long BilledSeconds { get; }
    public string Cause { get; }
    public decimal PricePerSecond { get; }
    public long AmountMillionths { get; }
    public string Currency { get; }
    public string? NodeId { get; }
    public DateTime? StartedAt { get; }
    public DateTime EndedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
