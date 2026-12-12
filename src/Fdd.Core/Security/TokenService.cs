using System.Security.Cryptography;
using System.Text;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Security;

public sealed record IssuedToken(Guid Id, string Token, DateTime? ExpiresAt);

public sealed record TokenInfo(Guid Id, string Person, string Email, string Name, string Prefix, DateTime CreatedAt,
    DateTime? ExpiresAt, DateTime? LastUsedAt, DateTime? RevokedAt);

public sealed record SignedIn(Guid PersonId, Guid ProjectId);

/// <summary>
/// Issues, checks and revokes personal access tokens for a team server. Infrastructure, not a command: tokens are
/// created and revoked by an admin with the CLI on the server, and checked on every request. A token is never
/// returned again after it is issued, and never passes through the AI agent.
/// </summary>
public sealed class TokenService(FddDbContext db, TimeProvider clock)
{
    public const string TokenPrefix = "fdd_";
    private static readonly TimeSpan UsageResolution = TimeSpan.FromMinutes(5);

    public async Task<Result<IssuedToken>> CreateAsync(Guid projectId, string email, string name, int? expiresInDays, CancellationToken ct)
    {
        var person = await db.People.SingleOrDefaultAsync(p => p.Email == email.Trim(), ct);
        if (person is null || !await db.PersonRoles.AnyAsync(pr => pr.PersonId == person.Id && pr.ProjectId == projectId, ct))
            return Error.NotFound($"{email} is not in this project. Add them first (add_person, or fdd server init).");
        if (expiresInDays is < 1)
            return Error.Invalid("A token lasts at least one day.");

        var token = TokenPrefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var now = clock.GetUtcNow().UtcDateTime;
        var record = new PersonToken(projectId, person.Id, string.IsNullOrWhiteSpace(name) ? "token" : name.Trim(),
            token[..(TokenPrefix.Length + 6)], Hash(token), expiresInDays is { } days ? now.AddDays(days) : null);
        db.PersonTokens.Add(record);
        await db.SaveChangesAsync(ct);
        return new IssuedToken(record.Id, token, record.ExpiresAt);
    }

    /// <summary>Who a token signs in, or null. Records when it was last used (at most every few minutes).</summary>
    public async Task<SignedIn?> ValidateAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || !token.StartsWith(TokenPrefix, StringComparison.Ordinal))
            return null;
        var hash = Hash(token.Trim());
        var record = await db.PersonTokens.SingleOrDefaultAsync(t => t.Hash == hash, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        if (record is null || !record.IsValidAt(now))
            return null;
        // The person must still be in the project.
        if (!await db.PersonRoles.AnyAsync(pr => pr.PersonId == record.PersonId && pr.ProjectId == record.ProjectId, ct))
            return null;

        if (record.LastUsedAt is null || now - record.LastUsedAt > UsageResolution)
        {
            record.MarkUsed(now);
            await db.SaveChangesAsync(ct);
        }
        return new SignedIn(record.PersonId, record.ProjectId);
    }

    public async Task<IReadOnlyList<TokenInfo>> ListAsync(Guid projectId, CancellationToken ct) =>
        await (
                from t in db.PersonTokens.AsNoTracking()
                join p in db.People.AsNoTracking() on t.PersonId equals p.Id
                where t.ProjectId == projectId
                orderby p.Name, t.CreatedAt
                select new TokenInfo(t.Id, p.Name, p.Email, t.Name, t.Prefix, t.CreatedAt, t.ExpiresAt, t.LastUsedAt, t.RevokedAt))
            .ToListAsync(ct);

    public async Task<Result> RevokeAsync(Guid projectId, Guid tokenId, CancellationToken ct)
    {
        var record = await db.PersonTokens.SingleOrDefaultAsync(t => t.Id == tokenId && t.ProjectId == projectId, ct);
        if (record is null)
            return Error.NotFound($"No token {tokenId} in this project.");
        record.Revoke(clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
