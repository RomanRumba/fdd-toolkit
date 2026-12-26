using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;

namespace Fdd.Core.Features.Design.Queries.GetDesign;

/// <summary>The design of a feature: approach, task list with progress, review state, and its schema changes.</summary>
public sealed record GetDesignQuery(Guid WorkItemId) : IQuery<Result<DesignView>>;

/// <param name="AsBuilt">Where the built code differs from this design, or "none"; null before the build is submitted.</param>
public sealed record DesignView(
    Guid WorkItemId,
    WorkItemStatus Status,
    DesignState State,
    string? Approach,
    Guid? DesignedById,
    DateTime? DesignedAt,
    bool ReviewRequired,
    DesignReviewView? Review,
    IReadOnlyList<TaskView> Tasks,
    IReadOnlyList<SchemaChangeView> SchemaChanges,
    string? FeatureFilePath,
    string? AsBuilt = null);

/// <summary>The latest design review: "Pending", "Approved" or "ChangesRequested" (the designer changes it and saves again).</summary>
public sealed record DesignReviewView(string Decision, string? Reviewer, string? Reason, DateTime? DecidedAt);

public sealed record TaskView(Guid Id, int Order, string Title, WorkItemTaskStatus Status, DateTime? CompletedAt);
