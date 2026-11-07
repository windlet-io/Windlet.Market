using Evento;

namespace Domain.Commands;

/// <summary>
/// An account orders a workload by size, or by an offer or a filter (behavioralstate/spec#252: <see cref="Asked"/> and the offers it
/// accepts, <see cref="Accepted"/>, never with a size). The edge validated what it asked for against its menu and wrote its floors and its
/// price here after validation (MemoryBytes, ComputeApi, ComputeVersion, HostMemoryBytes, PricePerSecond, Currency), with who sent it: the
/// market places and bills by what the order carries, never by a menu of its own.
/// </summary>
public class RunJob : Command
{
    /// <summary>The order's id, minted by the client: the stream key and the correlation of every fact about it.</summary>
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    /// <summary>The size ordered; null on an order by an offer or a filter.</summary>
    public string? Size { get; set; }
    /// <summary>The offer's or the filter's id the order asked for (spec#252); null on an order by size.</summary>
    public string? Asked { get; set; }
    /// <summary>The offers an order by an offer or a filter accepts, each at its price per second now, its disk included, written by the edge.</summary>
    public List<OfferPrice>? Accepted { get; set; }
    public string Image { get; set; } = string.Empty;
    public List<string>? Args { get; set; }
    public int? DeadlineSeconds { get; set; }
    public long MemoryBytes { get; set; }
    public string ComputeApi { get; set; } = string.Empty;
    public string? ComputeVersion { get; set; }
    /// <summary>The size's floor on the host memory a node gives the job; null when the size has none.</summary>
    public long? HostMemoryBytes { get; set; }
    public long? DiskBytes { get; set; }
    /// <summary>The image's layers as the platform's registry holds them, written by the edge; null when the image is elsewhere.</summary>
    public long? ImageBytes { get; set; }
    /// <summary>The least room a node must be able to pull an image into to be given the order (spec#287), written by the edge from its size; null or 0 when it has none.</summary>
    public long? ImageRoomFloorBytes { get; set; }
    /// <summary>The least speed a node's link must have measured to be given the order (spec#287), in bytes a second, written by the edge from its size; null or 0 when it has none.</summary>
    public long? DownloadFloorBytesPerSecond { get; set; }
    /// <summary>What the order asked to reach: sites, or null for no network at all.</summary>
    public string? Network { get; set; }
    /// <summary>The sites the platform lets a job reach, written by the edge; null without a network.</summary>
    public List<string>? Sites { get; set; }
    /// <summary>The one port the job answers on, reached through the platform's gateway; null when it answers on none.</summary>
    public int? Port { get; set; }
    /// <summary>The address the gateway answers the order at, written by the edge when it asks for a port; null without one.</summary>
    public string? Endpoint { get; set; }
    /// <summary>Whether what the job moves into /land reaches the account's storage as it runs (spec#218).</summary>
    public bool? Land { get; set; }
    public List<string>? Inputs { get; set; }
    public List<InputObject>? ResolvedInputs { get; set; }
    public decimal PricePerSecond { get; set; }
    public string Currency { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}

public class OfferPrice
{
    public string Offer { get; set; } = string.Empty;
    public decimal PricePerSecond { get; set; }
    public string Model { get; set; } = string.Empty;
    public List<string>? DeviceNames { get; set; }
}

public class InputObject
{
    public string Key { get; set; } = string.Empty;
    public long Bytes { get; set; }
}
