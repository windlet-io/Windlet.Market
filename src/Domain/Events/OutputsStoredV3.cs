namespace Domain.Events;

/// <summary>
/// An order's output stored in the account's own store (Windlet.Ui#288): written there by the node that ran it, with a key the platform
/// never holds. Store is the store's URL as the account's storage.own_store setting named it, Sha256 the archive's hash as the node
/// reported it; the platform cannot read the archive, so Bytes too is the node's word.
/// </summary>
public class OutputsStoredV3 : Evento.Event
{
    public OutputsStoredV3(long bytes, IList<ArchivedFile> files, int fileCount, bool filesTruncated, int seconds, string archive, string store, string sha256, DateTime storedAt, IDictionary<string, string> metadata)
    {
        Bytes = bytes;
        Files = files;
        FileCount = fileCount;
        FilesTruncated = filesTruncated;
        Seconds = seconds;
        Archive = archive;
        Store = store;
        Sha256 = sha256;
        StoredAt = storedAt;
        Metadata = metadata;
    }

    public long Bytes { get; }
    public IList<ArchivedFile> Files { get; }
    public int FileCount { get; }
    public bool FilesTruncated { get; }
    public int Seconds { get; }
    public string Archive { get; }
    public string Store { get; }
    public string Sha256 { get; }
    public DateTime StoredAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
