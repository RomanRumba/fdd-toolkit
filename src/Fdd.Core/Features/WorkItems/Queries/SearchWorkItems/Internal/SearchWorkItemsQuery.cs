using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.WorkItems.Queries.SearchWorkItems;

/// <summary>
/// Finds features and bugs in this project: by words in the title and summary, or by ref (e.g. FDD-1a2b3c4d), optionally
/// only of one type or status, or only those linked to an earlier feature. With no text, the newest first.
/// </summary>
public sealed record SearchWorkItemsQuery(
    string? Text = null,
    WorkItemType? Type = null,
    IReadOnlyList<WorkItemStatus>? Statuses = null,
    Guid? RelatedToId = null,
    int Limit = 10) : IQuery<IReadOnlyList<WorkItemMatch>>;

public sealed record WorkItemMatch(
    Guid Id,
    string Ref,
    WorkItemType Type,
    string Title,
    WorkItemStatus Status,
    Severity? Severity,
    int? Priority,
    Guid? RelatedFeatureId,
    DateTime CreatedAt,
    DateTime? CompletedAt,
    double Score);
