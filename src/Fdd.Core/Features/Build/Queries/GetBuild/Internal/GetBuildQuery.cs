using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Features.Design.Queries.GetDesign;
using Fdd.Core.Features.Documents;

namespace Fdd.Core.Features.Build.Queries.GetBuild;

/// <summary>
/// Where the build of a feature stands: tasks and progress, the reference for commit messages, the code review, and
/// whether it can be completed.
/// </summary>
public sealed record GetBuildQuery(Guid WorkItemId) : IQuery<Result<BuildView>>;

/// <param name="ReviewByFreshAgent">
/// The review is pending and no other developer is in the project: the builder starts a fresh agent with /review to do it.
/// </param>
/// <param name="AsBuilt">How the code differs from the analysis and the design, or "none"; null before the first submission.</param>
/// <param name="ChangesSinceApproval">In review: what changed in the write-up since its approval, without Analysis and Design.</param>
public sealed record BuildView(
    Guid WorkItemId,
    string Ref,
    WorkItemStatus Status,
    int TasksDone,
    int TasksTotal,
    IReadOnlyList<TaskView> Tasks,
    CodeReviewState Review,
    string? Builder,
    string? ReviewSummary,
    bool CanComplete,
    string? FeatureFilePath,
    IReadOnlyList<SchemaChangeView> SchemaChanges,
    bool ReviewByFreshAgent = false,
    string? AsBuilt = null,
    DocumentChanges? ChangesSinceApproval = null);
