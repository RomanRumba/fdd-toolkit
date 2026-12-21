using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.CodeSync.Commands.RecordCodeSync;

/// <summary>
/// /sync-code: the records are now up to date with this commit. PreviousCommit is the commit the sync started from
/// (empty the first time); when someone else synced meanwhile, the command is refused.
/// </summary>
[RequiresRole(BuiltInRoles.SeniorDeveloper, BuiltInRoles.ProjectOwner)]
[HumanOnly("a human confirms that the records match the codebase.")]
public sealed record RecordCodeSyncCommand(string Commit, string Branch, string Summary, string? PreviousCommit = null) : ICommand<Result>;
