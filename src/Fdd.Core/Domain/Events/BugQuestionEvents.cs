namespace Fdd.Core.Domain.Events;

/// <summary>A developer asked the reporter of a bug a question; the bug waits for the answer. The reporter is told.</summary>
public sealed record BugQuestionAsked(Guid WorkItemId, Guid ProjectId, Guid AskedById, string Question) : IDomainEvent;

/// <summary>The reporter answered (or a developer withdrew the question); the bug is back in the queue. The asker is told.</summary>
public sealed record BugQuestionAnswered(Guid WorkItemId, Guid ProjectId, Guid AnsweredById, Guid AskedById, string Answer) : IDomainEvent;
