using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;

namespace Fdd.Core.Features.CodeSync.Commands.RecordDeliveredFeature;

/// <summary>
/// /sync-code: records a feature whose code is in the codebase already, built without the toolkit. It is completed at
/// once, with its write-up as the final version, and names the pull request or commit that delivered it. With
/// WorkItemId, a feature the toolkit knows, and whose build did not start here, is completed that way instead.
/// Optionally linked to the tracker item it came from. No approval, design or code review is recorded, because none
/// was done here. Humans only: it steps over those gates.
/// </summary>
[RequiresRole(BuiltInRoles.SeniorDeveloper, BuiltInRoles.ProjectOwner)]
[HumanOnly("it completes a feature without the approval, design and review steps, so a human confirms it.")]
public sealed record RecordDeliveredFeatureCommand(
    string DeliveredIn,
    DateTime DeliveredAt,
    string Content,
    string? Title = null,
    string? Description = null,
    Guid? WorkItemId = null,
    Guid? OwnerClassId = null,
    IReadOnlyList<Guid>? TouchedClassIds = null,
    Guid? FeatureSetId = null,
    Guid? ExternalConnectionId = null,
    string? ExternalId = null) : ICommand<Result<DeliveredFeature>>;

/// <param name="FileToRemove">The feature file to delete, when the toolkit knew the feature and had one.</param>
/// <param name="UnappliedSchemaChanges">Changes the toolkit planned for the feature that are not marked as applied.</param>
public sealed record DeliveredFeature(
    Guid WorkItemId, string Ref, string? FileToRemove, int EntriesActivated, IReadOnlyList<SchemaChangeView> UnappliedSchemaChanges);
