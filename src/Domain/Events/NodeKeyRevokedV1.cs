namespace Domain.Events;

/// <summary>The node's key ended: it opens nothing, and the node takes no order until its name is registered again.</summary>
public class NodeKeyRevokedV1 : Evento.Event
{
    public NodeKeyRevokedV1(DateTime revokedAt, IDictionary<string, string> metadata)
    {
        RevokedAt = revokedAt;
        Metadata = metadata;
    }

    public DateTime RevokedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
