using Evento;

namespace Domain.Commands;

/// <summary>An administrator, or an account's owner, admin or their agent, starts onboarding a node; the edge minted the one-time token, answered it once in the startup script, and sends its hash and expiry.</summary>
public class OnboardNode : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
