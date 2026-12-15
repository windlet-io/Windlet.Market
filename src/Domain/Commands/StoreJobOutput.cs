using Evento;

namespace Domain.Commands;

public class StoreJobOutput : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public long Bytes { get; set; }
    public List<StoredFile>? Files { get; set; }
    public bool FilesTruncated { get; set; }
    public int Seconds { get; set; }
    public string? Archive { get; set; }
    public string? Store { get; set; }
    public string? Sha256 { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}

public class StoredFile
{
    public string Path { get; set; } = string.Empty;
    public long Bytes { get; set; }
    public long? Offset { get; set; }
}
