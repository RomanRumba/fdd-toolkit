using Fdd.Core.Domain.Schema;

namespace Fdd.Core.Domain.WorkItems;

/// <summary>What /analyze found, as the domain needs it. Schema changes are passed only as their impact levels.</summary>
public sealed record AnalysisInput(
    IReadOnlyList<RequirementInput> Requirements,
    Guid OwnerClassId,
    IReadOnlyList<Guid> TouchedClassIds,
    IReadOnlyList<DependencyInput> DependsOn,
    IReadOnlyList<SchemaImpact> SchemaChangeImpacts,
    Difficulty Difficulty,
    double CoreLikelihood,
    string CoreReasons,
    bool? TouchesCoreSystem = null);

public sealed record RequirementInput(RequirementKind Kind, string Text);

/// <summary>One finding from /criticize or /review: what is wrong, how much it matters, and where the evidence is.</summary>
public sealed record FindingInput(FindingSeverity Severity, string Text, string Evidence);

public sealed record DependencyInput(Guid WorkItemId, string? Reason);

public enum CoreOutcome
{
    /// <summary>At or above the high cutoff: flagged, and the people marked for core features are notified.</summary>
    Flagged,
    /// <summary>At or below the low cutoff: cleared.</summary>
    Cleared,
    /// <summary>Between the cutoffs: a developer decides.</summary>
    NeedsConfirmation,
}

public sealed record DesignOutcome(WorkItemStatus Status, int Tasks, bool ReviewRequired);

public enum DesignState
{
    NotDesigned,
    WaitingForReview,
    ChangesRequested,
    /// <summary>Approved, or no review needed: ready for /build.</summary>
    Ready,
}

public enum CodeReviewState
{
    /// <summary>The project does not review code before completion.</summary>
    NotRequired,
    NotRequested,
    Pending,
    ChangesRequested,
    Passed,
}

public sealed record AnalysisOutcome(WorkItemStatus Status, SchemaImpact SchemaImpact, CoreOutcome Core, bool AwaitingConfirmation);
