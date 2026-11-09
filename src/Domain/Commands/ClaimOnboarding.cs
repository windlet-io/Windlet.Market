using Evento;

namespace Domain.Commands;

/// <summary>The machine claims its onboarding: the edge took its token and the hash of the key it made, and sends both hashes, and whether the node opens at once: an account's does, the fleet's waits for an administrator.</summary>
public class ClaimOnboarding : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Node { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public bool Opens { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
