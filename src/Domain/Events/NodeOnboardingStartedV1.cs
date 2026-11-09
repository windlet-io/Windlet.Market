namespace Domain.Events;

/// <summary>Onboarding started for a node, on the fleet or on an account: the one-time token's hash, never the token, and when it stops working. Sent again while the node is still onboarding, it replaces the token.</summary>
public class NodeOnboardingStartedV1 : Evento.Event
{
    public NodeOnboardingStartedV1(string tenantId, string name, string tokenHash, DateTime expiresAt, DateTime startedAt, IDictionary<string, string> metadata)
    {
        TenantId = tenantId;
        Name = name;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        StartedAt = startedAt;
        Metadata = metadata;
    }

    public string TenantId { get; }
    public string Name { get; }
    public string TokenHash { get; }
    public DateTime ExpiresAt { get; }
    public DateTime StartedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
