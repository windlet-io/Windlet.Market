using Evento;

namespace Domain.Commands;

/// <summary>
/// An account orders a workload by size. The edge validated the size against its menu and wrote the size's floors and its
/// price here after validation (MemoryBytes, ComputeApi, ComputeVersion, HostMemoryBytes, PricePerSecond, Currency), with who sent it: the
/// market places and bills by what the order carries, never by a menu of its own.
/// </summary>
public class RunJob : Command
{
    /// <summary>The order's id, minted by the client: the stream key and the correlation of every fact about it.</summary>
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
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

public class InputObject
{
    public string Key { get; set; } = string.Empty;
    public long Bytes { get; set; }
}
