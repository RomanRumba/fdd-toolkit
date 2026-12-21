using Fdd.Core.Abstractions;

namespace Fdd.Core.Domain.Code;

/// <summary>
/// A commit of the codebase that the toolkit's records are up to date with. /sync-code reads what changed after the
/// newest one, and adds the next one. Append-only: the rows are the history of the syncs.
/// </summary>
public sealed class CodeSyncPoint : Entity
{
    public const int BranchLength = 255;

    private CodeSyncPoint() { }

    public Guid ProjectId { get; private set; }

    /// <summary>1 for the project's first. Unique in the project, so two syncs at once cannot both save.</summary>
    public int Number { get; private set; }

    /// <summary>The full commit id.</summary>
    public string Commit { get; private set; } = "";
    public string Branch { get; private set; } = "";

    /// <summary>What the sync changed in the records, in a few lines.</summary>
    public string Summary { get; private set; } = "";
    public Guid SyncedById { get; private set; }

    /// <summary>
    /// The next point after <paramref name="latest"/>. <paramref name="previousCommit"/> is the commit the sync started
    /// from: when someone else synced meanwhile, it is not the latest, and nothing is saved.
    /// </summary>
    public static Result<CodeSyncPoint> Next(
        CodeSyncPoint? latest, Guid projectId, Guid by, string commit, string branch, string summary, string? previousCommit)
    {
        var id = Normal(commit);
        if (id is null || id.Length is not (40 or 64) || !id.All(char.IsAsciiHexDigit))
            return Error.Invalid("Give the full commit id (git rev-parse <commit>), not a branch or a short id.");
        if (string.IsNullOrWhiteSpace(branch) || branch.Trim().Length > BranchLength)
            return Error.Invalid("Give the branch that was synced.");
        if (string.IsNullOrWhiteSpace(summary))
            return Error.Invalid("Say in a few lines what the sync changed, or that it is the starting point.");
        if (Normal(previousCommit) != latest?.Commit)
            return Error.Conflict(latest is null
                ? "This project was never synced, so there is no previous commit. Leave previousCommit out."
                : $"The last synced commit is {latest.Commit}, not {previousCommit?.Trim() ?? "empty"}. Someone else may have synced. Call get_code_sync, and start from its commit.");
        if (latest?.Commit == id)
            return Error.Conflict("That commit is synced already. There is nothing new to record.");

        return new CodeSyncPoint
        {
            ProjectId = projectId,
            Number = (latest?.Number ?? 0) + 1,
            Commit = id,
            Branch = branch.Trim(),
            Summary = summary.Trim(),
            SyncedById = by,
        };
    }

    private static string? Normal(string? commit) => string.IsNullOrWhiteSpace(commit) ? null : commit.Trim().ToLowerInvariant();
}
