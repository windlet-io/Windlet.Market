namespace Domain.Events;

public class OutputListedV1 : Evento.Event
{
    public OutputListedV1(int from, IList<OutputFile> files, DateTime listedAt, IDictionary<string, string> metadata)
    {
        From = from;
        Files = files;
        ListedAt = listedAt;
        Metadata = metadata;
    }

    public int From { get; }
    public IList<OutputFile> Files { get; }
    public DateTime ListedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
