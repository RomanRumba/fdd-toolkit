using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;

namespace Fdd.Core.Features.Review.Commands.ConfirmCompletion;

/// <summary>
/// A developer (or an agent, when agents.complete-feature is on) confirms the feature is done, after the definition of done is met and (when the project requires it)
/// the code review passed. The feature file's final content is archived; the owners' proposed decisions and notes for
/// this feature become active. Returns the feature file to delete from the repo, and any schema changes that are not
/// applied to the real database yet. AsBuilt says how the code differs from the design, or "none"; it is required when the
/// code was not submitted for a review, and otherwise replaces what the submission said.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsCompleteFeature)]
public sealed record ConfirmCompletionCommand(Guid WorkItemId, string FinalContent, string? AsBuilt = null) : ICommand<Result<Completion>>;

public sealed record Completion(string? FileToRemove, int EntriesActivated, IReadOnlyList<SchemaChangeView> UnappliedSchemaChanges);
