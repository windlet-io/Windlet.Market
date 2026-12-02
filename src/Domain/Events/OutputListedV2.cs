namespace Domain.Events;

public class OutputListedV2 : Evento.Event
{
    public OutputListedV2(int from, IList<ArchivedFile> files, DateTime listedAt, IDictionary<string, string> metadata)
    {
        From = from;
        Files = files;
        ListedAt = listedAt;
        Metadata = metadata;
    }

    public int From { get; }
    public IList<ArchivedFile> Files { get; }
    public DateTime ListedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
