using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.CodeSync.Queries.GetCodeSync;

/// <summary>The commit of the codebase that the records are up to date with. Anyone in the project.</summary>
public sealed record GetCodeSyncQuery : IQuery<Result<CodeSyncView>>;

/// <param name="Synced">False when nobody synced yet: the other values are then empty.</param>
/// <param name="Syncs">How many syncs there were.</param>
public sealed record CodeSyncView(
    bool Synced, string? Commit = null, string? Branch = null, string? Summary = null, string? SyncedBy = null, DateTime? SyncedAt = null, int Syncs = 0);
