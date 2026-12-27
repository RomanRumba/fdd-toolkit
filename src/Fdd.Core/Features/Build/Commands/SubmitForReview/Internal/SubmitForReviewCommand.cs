using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;

namespace Fdd.Core.Features.Build.Commands.SubmitForReview;

/// <summary>
/// Sends the built code for review by a fresh agent, when the project reviews code before completion. Every task must
/// be done or skipped. The summary tells the reviewer what changed and where. AsBuilt says how the code differs from the
/// analysis and the design, or "none". When SchemaChanges is given, it replaces the feature's unapplied schema changes.
/// FeatureFile is the feature file as it is now, so the reviewers see what changed since the approval; an agent must give it.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsBuild)]
[EndsStage]
public sealed record SubmitForReviewCommand(
    Guid WorkItemId, string Summary, string AsBuilt, IReadOnlyList<ProposedSchemaChange>? SchemaChanges = null, string? FeatureFile = null) : ICommand<Result>;
