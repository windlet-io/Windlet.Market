namespace Domain.Events;

/// <summary>One input: its path under /input, its bytes (0 for a file in the account's own store, whose size the platform cannot read) and that store, if any.</summary>
public record ResolvedInputV2(string Key, long Bytes, string? Store);
