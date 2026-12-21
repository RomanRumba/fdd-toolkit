namespace Fdd.Core.Domain.WorkItems;

/// <summary>
/// The feedback thread. Comments from people, findings from /criticize and /review (those carry a severity and a
/// reference to their evidence), verdicts of agent panels, and the hand-offs between stages.
/// </summary>
public sealed class WorkItemComment : Entity, IWorkItemPart
{
    private WorkItemComment() { }

    internal WorkItemComment(
        Guid workItemId, CommentSource source, Guid? authorId, string body,
        FindingSeverity? severity = null, string? evidence = null, string? stage = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        WorkItemId = workItemId;
        Source = source;
        AuthorId = authorId;
        Body = body;
        Severity = severity;
        Evidence = evidence;
        Stage = stage;
    }

    public Guid WorkItemId { get; private set; }
    public CommentSource Source { get; private set; }
    public Guid? AuthorId { get; private set; }
    public string Body { get; private set; } = "";
    public FindingSeverity? Severity { get; private set; }
    public string? Evidence { get; private set; }
    public bool IsDismissed { get; private set; }

    public const int StageLength = 30;

    /// <summary>For a hand-off: the job it ends, e.g. design or panel-security.</summary>
    public string? Stage { get; private set; }

    public bool IsFinding => Source is CommentSource.Criticize or CommentSource.Review;

    internal void Dismiss() => IsDismissed = true;
}
