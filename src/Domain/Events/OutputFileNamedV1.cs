namespace Domain.Events;

/// <summary>The name a person gave one file of the order's stored output (Windlet.Ui#252), by its path as the output lists it; a null Name gives the file back its made name.</summary>
public class OutputFileNamedV1 : Evento.Event
{
    public OutputFileNamedV1(string path, string? name, DateTime namedAt, IDictionary<string, string> metadata)
    {
        Path = path;
        Name = name;
        NamedAt = namedAt;
        Metadata = metadata;
    }

    public string Path { get; }
    public string? Name { get; }
    public DateTime NamedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
