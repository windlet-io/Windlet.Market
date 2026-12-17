namespace Domain.Events;

/// <summary>
/// The order runs on one node of its account only (Windlet.Ui#288): the node whose own disk is the account's store (<c>local:&lt;node&gt;:&lt;path&gt;</c>),
/// since its inputs are read from there and its output and landed files written there. Told right after the order is queued; it is placed on no other node.
/// </summary>
public class JobHeldToNodeV1 : Evento.Event
{
    public JobHeldToNodeV1(string node, string store, DateTime heldAt, IDictionary<string, string> metadata)
    {
        Node = node;
        Store = store;
        HeldAt = heldAt;
        Metadata = metadata;
    }

    public string Node { get; }
    public string Store { get; }
    public DateTime HeldAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
