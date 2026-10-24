namespace Domain.Events;

/// <summary>A machine registered as a node of the account, with its key's hash: never the key.</summary>
public class NodeRegisteredV1 : Evento.Event
{
    public NodeRegisteredV1(string tenantId, string name, string keyHash, DateTime registeredAt, IDictionary<string, string> metadata)
    {
        TenantId = tenantId;
        Name = name;
        KeyHash = keyHash;
        RegisteredAt = registeredAt;
        Metadata = metadata;
    }

    public string TenantId { get; }
    public string Name { get; }
    public string KeyHash { get; }
    public DateTime RegisteredAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
