using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Visions.Queries.GetVision;

/// <summary>The project's vision: its text, criteria, features, and what stops or pauses agents that loop on it.</summary>
public sealed record GetVisionQuery : IQuery<Result<VisionView>>;

/// <param name="Blockers">Settings that stop agents from working on the vision on their own.</param>
/// <param name="Pauses">Steps that wait for a human while agents work on it.</param>
public sealed record VisionView(
    Guid Id, string Ref, string Title, VisionStatus Status, string Content, IReadOnlyList<CriterionView> Criteria,
    int MaxFeatures, int Rounds, IReadOnlyList<VisionFeature> Features, IReadOnlyList<string> Blockers, IReadOnlyList<string> Pauses);

public sealed record CriterionView(int Number, string Text, bool IsMet, string? Evidence, DateTime? CheckedAt);

public sealed record VisionFeature(Guid Id, string Ref, string Title, Domain.WorkItems.WorkItemStatus Status, int Criterion)
{
    public bool IsOpen => Status is not (Domain.WorkItems.WorkItemStatus.Completed or Domain.WorkItems.WorkItemStatus.Cancelled
        or Domain.WorkItems.WorkItemStatus.Rejected);
}
