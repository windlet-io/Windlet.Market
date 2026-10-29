namespace Domain.Events;

public class OutputsStoredV1 : Evento.Event
{
    public OutputsStoredV1(long bytes, IList<OutputFile> files, int fileCount, bool filesTruncated, int seconds, DateTime storedAt, IDictionary<string, string> metadata)
    {
        Bytes = bytes;
        Files = files;
        FileCount = fileCount;
        FilesTruncated = filesTruncated;
        Seconds = seconds;
        StoredAt = storedAt;
        Metadata = metadata;
    }

    public long Bytes { get; }
    public IList<OutputFile> Files { get; }
    public int FileCount { get; }
    public bool FilesTruncated { get; }
    public int Seconds { get; }
    public DateTime StoredAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
