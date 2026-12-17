namespace Domain.Services;

/// <summary>
/// A node's name is unique on its account, and every command that names a node names it by account and name: its stream id is
/// derived from the two (RFC 4122 name-based), so registering a name again reaches the same node and replaces its key.
/// </summary>
public static class NodeIds
{
    private static readonly Guid Nodes = Guid.Parse("4f1c7a52-9b3e-4d8a-a6f0-2e5b8c9d1a37");

    /// <summary>The name shape a node (and a size) has: windlet-node's NAME_SHAPE (<c>\z</c>, since <c>$</c> also matches before a final newline).</summary>
    public static readonly System.Text.RegularExpressions.Regex NameShape = new(@"^[a-z0-9][a-z0-9-]{0,63}\z", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>The shape of a node setting's name; the edge holds the list of them.</summary>
    public static readonly System.Text.RegularExpressions.Regex SettingShape = new(@"^[a-z][a-z_]{0,63}\z", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static string Of(string tenantId, string name) => Deterministic.Create(Nodes, $"{tenantId}/{name}").ToString();
}
