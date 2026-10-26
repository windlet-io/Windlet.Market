namespace Domain.Events;

/// <summary>The machine claimed its onboarding with the token, before it expired, and the hash of the key it made itself: never the key.</summary>
public class NodeOnboardedV1 : Evento.Event
{
    public NodeOnboardedV1(string keyHash, DateTime onboardedAt, IDictionary<string, string> metadata)
    {
        KeyHash = keyHash;
        OnboardedAt = onboardedAt;
        Metadata = metadata;
    }

    public string KeyHash { get; }
    public DateTime OnboardedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
