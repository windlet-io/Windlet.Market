using Evento;

namespace Domain.Commands;

/// <summary>
/// An account orders a workload by what it accepts (Windlet.Ui#141: <see cref="Asked"/> and the offers it accepts,
/// <see cref="Accepted"/>; its own card since Windlet.Ui#171). The edge validated what it asked for and wrote its floors and its prices here after
/// validation (MemoryBytes, ComputeApi, ComputeVersion, HostMemoryBytes, the accepted prices, Currency), with who sent it: the market places
/// and bills by what the order carries, never by a menu of its own. An order by size and a node's floors are retired (Windlet.Ui#234).
/// </summary>
public class RunJob : Command
{
    /// <summary>The order's id, minted by the client: the stream key and the correlation of every fact about it.</summary>
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    /// <summary>The offer's id the order asked for (Windlet.Ui#141).</summary>
    public string? Asked { get; set; }
    /// <summary>The offers the order accepts, each at its price per second now, its disk included, written by the edge.</summary>
    public List<OfferPrice>? Accepted { get; set; }
    public string Image { get; set; } = string.Empty;
    public List<string>? Args { get; set; }
    public int? DeadlineSeconds { get; set; }
    public long MemoryBytes { get; set; }
    public string ComputeApi { get; set; } = string.Empty;
    public string? ComputeVersion { get; set; }
    /// <summary>The floor on the host memory a node gives the job; null when there is none.</summary>
    public long? HostMemoryBytes { get; set; }
    public long? DiskBytes { get; set; }
    /// <summary>The image's layers as the platform's registry holds them, written by the edge; null when the image is elsewhere.</summary>
    public long? ImageBytes { get; set; }
    /// <summary>What the order asked to reach: sites, or null for no network at all.</summary>
    public string? Network { get; set; }
    /// <summary>The sites the platform lets a job reach, written by the edge; null without a network.</summary>
    public List<string>? Sites { get; set; }
    /// <summary>The one port the job answers on, reached through the platform's gateway; null when it answers on none.</summary>
    public int? Port { get; set; }
    /// <summary>The address the gateway answers the order at, written by the edge when it asks for a port; null without one.</summary>
    public string? Endpoint { get; set; }
    /// <summary>Whether what the job moves into /land reaches the account's storage as it runs (Windlet.Ui#108).</summary>
    public bool? Land { get; set; }
    public int? KeepDays { get; set; }
    /// <summary>What the order is for, in its sender's words (Windlet.Ui#281); null when it has none.</summary>
    public string? Name { get; set; }
    /// <summary>The one node of its account the order runs on, the node whose own disk is the account's store (Windlet.Ui#288); null for any.</summary>
    public string? Node { get; set; }
    /// <summary>That store, <c>local:&lt;Node&gt;:&lt;path&gt;</c>, with <see cref="Node"/>.</summary>
    public string? Store { get; set; }
    public List<string>? Inputs { get; set; }
    public List<InputObject>? ResolvedInputs { get; set; }
    /// <summary>What the edge still writes; an order is billed at its accepted offers' prices (<see cref="Accepted"/>), never at this.</summary>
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
    public string? Store { get; set; }
}
