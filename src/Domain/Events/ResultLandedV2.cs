namespace Domain.Events;

/// <summary>
/// One file the order's job moved into /land is stored in the account's own store (Windlet.Ui#288): written there by the node that ran
/// it, with a key the platform never holds. Store is the store's URL as the account's storage.own_store setting named it; the platform
/// cannot read the file, so Bytes and Sha256 are the node's word. It stands whatever the order's end.
/// </summary>
public class ResultLandedV2 : Evento.Event
{
    public ResultLandedV2(string name, long bytes, string sha256, string store, DateTime landedAt, IDictionary<string, string> metadata)
    {
        Name = name;
        Bytes = bytes;
        Sha256 = sha256;
        Store = store;
        LandedAt = landedAt;
        Metadata = metadata;
    }

    public string Name { get; }
    public long Bytes { get; }
    public string Sha256 { get; }
    public string Store { get; }
    public DateTime LandedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
