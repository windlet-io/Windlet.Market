namespace Domain.Events;

/// <summary>
/// One file the order's job moved into /land is stored on the account's storage, its size read from the store (Windlet.Ui#108). Sha256 is the
/// node's word, as an output's listing is. It stands whatever the order's end.
/// </summary>
public class ResultLandedV1 : Evento.Event
{
    public ResultLandedV1(string name, long bytes, string sha256, DateTime landedAt, IDictionary<string, string> metadata)
    {
        Name = name;
        Bytes = bytes;
        Sha256 = sha256;
        LandedAt = landedAt;
        Metadata = metadata;
    }

    public string Name { get; }
    public long Bytes { get; }
    public string Sha256 { get; }
    public DateTime LandedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
