using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Bugs.Commands.RecordBugVerdict;

/// <summary>
/// The verdict after testing a fix: Verified (gone), Partial (better, not gone) or Failed. The reporter or a developer.
/// Partial and failed need notes and go back to assessment. On verified, the owners' proposed entries for the bug become
/// active.
/// </summary>
[AgentStep(SettingKeys.AgentsBugs)]
public sealed record RecordBugVerdictCommand(Guid WorkItemId, WorkItemStatus Verdict, string? Notes) : ICommand<Result>;
