using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.WorkItems.Queries.ListComments;

/// <summary>
/// A work item's comment thread, oldest first: people's feedback and findings from /criticize and /review. For an agent,
/// the verdicts of a panel round that is still open are hidden.
/// </summary>
public sealed record ListCommentsQuery(Guid WorkItemId) : IQuery<Result<IReadOnlyList<CommentView>>>;

public sealed record CommentView(
    Guid Id,
    CommentSource Source,
    string? Author,
    string Body,
    FindingSeverity? Severity,
    string? Evidence,
    bool IsDismissed,
    DateTime CreatedAt,
    string? Stage = null);
