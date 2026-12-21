namespace Fdd.Core.Domain.WorkItems;

public enum WorkItemType
{
    Feature,
    Bug,
}

/// <summary>
/// One status column for features and bugs. Which values a type may use, and how it may move
/// between them, is defined in <see cref="WorkItemTransitions"/>.
/// </summary>
public enum WorkItemStatus
{
    // Features
    Draft,
    WaitingForApproval,
    /// <summary>Approved. Shown to stakeholders as "waiting for analysis".</summary>
    Accepted,
    Rejected,
    NeedsClarification,
    Analyzed,
    InDesign,
    InBuild,
    InReview,
    Completed,

    // Bugs
    Reported,
    Assessing,
    Fixing,
    Testing,
    Verified,
    Partial,
    Failed,

    // Both
    Cancelled,
}

public enum Severity
{
    Minor,
    Critical,
}

public enum Difficulty
{
    Low,
    Medium,
    Hard,
}

public enum ApprovalStage
{
    /// <summary>Approval of the feature itself, in the sketching phase.</summary>
    Feature,
    /// <summary>Developer confirmation of the proposed schema changes and owner.</summary>
    AnalysisConfirmation,
    /// <summary>No longer used (removed in 0.15): kept so approvals recorded before still load.</summary>
    CoreSignOff,
    /// <summary>Senior developer review of the design before build.</summary>
    DesignReview,
    /// <summary>DBA admin sign-off on a large (off-hours) schema change.</summary>
    DbaSignOff,
    /// <summary>A fresh agent's review of the built code before completion.</summary>
    CodeReview,
}

public enum ApprovalDecision
{
    Pending,
    Approved,
    Rejected,
}

public enum CommentSource
{
    Person,
    Analyze,
    Criticize,
    Review,
    /// <summary>One expert's verdict in an agent panel.</summary>
    Panel,
    /// <summary>What a stage leaves for the next one.</summary>
    Handoff,
}

public enum FindingSeverity
{
    Info,
    Minor,
    Major,
    Critical,
}

public enum RequirementKind
{
    Functional,
    NonFunctional,
}

public enum WorkItemTaskStatus
{
    Todo,
    InProgress,
    Done,
    Skipped,
}
