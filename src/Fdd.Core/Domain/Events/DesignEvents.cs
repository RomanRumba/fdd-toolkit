using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Domain.Events;

/// <summary>A design waits for a senior developer's review.</summary>
public sealed record DesignReviewRequested(Guid WorkItemId, Guid ProjectId, Guid DesignedById, bool TouchesCoreSystem) : IDomainEvent;

/// <summary>Built code waits for review by someone other than the builder.</summary>
public sealed record CodeReviewRequested(Guid WorkItemId, Guid ProjectId, Guid SubmittedById, string? Summary) : IDomainEvent;

/// <summary>The code review passed, or asked for changes. The builder is told.</summary>
public sealed record CodeReviewed(Guid WorkItemId, Guid ProjectId, Guid ReviewedById, Guid BuiltById, bool Passed, string? Reason) : IDomainEvent;

/// <summary>A senior developer approved a design or asked for changes. The designer is told.</summary>
public sealed record DesignReviewed(
    Guid WorkItemId, Guid ProjectId, Guid ReviewedById, Guid DesignedById, ApprovalDecision Decision, string? Reason) : IDomainEvent;
