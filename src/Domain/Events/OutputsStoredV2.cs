namespace Domain.Events;

public class OutputsStoredV2 : Evento.Event
{
    public OutputsStoredV2(long bytes, IList<ArchivedFile> files, int fileCount, bool filesTruncated, int seconds, string archive, DateTime storedAt, IDictionary<string, string> metadata)
    {
        Bytes = bytes;
        Files = files;
        FileCount = fileCount;
        FilesTruncated = filesTruncated;
        Seconds = seconds;
        Archive = archive;
        StoredAt = storedAt;
        Metadata = metadata;
    }

    public long Bytes { get; }
    public IList<ArchivedFile> Files { get; }
    public int FileCount { get; }
    public bool FilesTruncated { get; }
    public int Seconds { get; }
    public string Archive { get; }
    public DateTime StoredAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
