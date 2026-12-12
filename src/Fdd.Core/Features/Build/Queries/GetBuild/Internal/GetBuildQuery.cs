using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Features.Design.Queries.GetDesign;

namespace Fdd.Core.Features.Build.Queries.GetBuild;

/// <summary>
/// Where the build of a feature stands: tasks and progress, the reference for commit messages, the code review, and
/// whether it can be completed.
/// </summary>
public sealed record GetBuildQuery(Guid WorkItemId) : IQuery<Result<BuildView>>;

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
    IReadOnlyList<SchemaChangeView> SchemaChanges);
