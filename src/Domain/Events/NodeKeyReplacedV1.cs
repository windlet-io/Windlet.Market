namespace Domain.Events;

/// <summary>The node's name registered again: a fresh key's hash, and the key it held before opens nothing.</summary>
public class NodeKeyReplacedV1 : Evento.Event
{
    public NodeKeyReplacedV1(string keyHash, DateTime replacedAt, IDictionary<string, string> metadata)
    {
        KeyHash = keyHash;
        ReplacedAt = replacedAt;
        Metadata = metadata;
    }

    public string KeyHash { get; }
    public DateTime ReplacedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
