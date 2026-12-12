namespace Fdd.Core.Domain.People;

/// <summary>
/// A personal access token: how a person signs in to a team server for one project. Only a hash is stored; the token
/// itself is shown once, when it is created. Revoked or expired tokens no longer sign anyone in.
/// </summary>
public sealed class PersonToken : Entity
{
    private PersonToken() { }

    internal PersonToken(Guid projectId, Guid personId, string name, string prefix, string hash, DateTime? expiresAt)
    {
        ProjectId = projectId;
        PersonId = personId;
        Name = name;
        Prefix = prefix;
        Hash = hash;
        ExpiresAt = expiresAt;
    }

    public Guid ProjectId { get; private set; }
    public Guid PersonId { get; private set; }

    /// <summary>What the token is for, e.g. "laptop".</summary>
    public string Name { get; private set; } = "";

    /// <summary>The token's first characters, to recognize it in a list.</summary>
    public string Prefix { get; private set; } = "";

    /// <summary>SHA-256 of the token, hex.</summary>
    public string Hash { get; private set; } = "";

    public DateTime? ExpiresAt { get; private set; }
    public DateTime? LastUsedAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    public bool IsValidAt(DateTime now) => RevokedAt is null && (ExpiresAt is null || ExpiresAt > now);

    internal void MarkUsed(DateTime now) => LastUsedAt = now;

    internal void Revoke(DateTime now) => RevokedAt ??= now;
}
