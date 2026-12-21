namespace Fdd.Core.Domain.WorkItems;

/// <summary>A point in a feature's cycle where someone other than the author decides whether the work may go on.</summary>
public enum ReviewGate
{
    /// <summary>The approval of the write-up.</summary>
    Feature,
    /// <summary>The confirmation of the analysis.</summary>
    Analysis,
    /// <summary>The review of the design, before build.</summary>
    Design,
    /// <summary>The review of the built code, before completion.</summary>
    Code,
}

/// <summary>The three experts of an agent panel. Flags, so the experts that gave a verdict in a round fit in one value.</summary>
[Flags]
public enum PanelExpert
{
    None = 0,
    /// <summary>Looks for new security risks.</summary>
    Security = 1,
    /// <summary>Knows how the system is hosted, and looks for changes to that infrastructure.</summary>
    Hosting = 2,
    /// <summary>Follows the project's coding setup, and looks for decisions that change the coding structure.</summary>
    Coding = 4,
    All = Security | Hosting | Coding,
}

/// <summary>What one expert found. The worst verdict of a round decides it.</summary>
public enum PanelOutcome
{
    /// <summary>Nothing to fix, and nothing a human must decide.</summary>
    Clear,
    /// <summary>Problems that the agent that did the work can fix: it does the work again.</summary>
    Problems,
    /// <summary>The work changes the hosting infrastructure, adds a security risk or changes the coding structure.</summary>
    HumanReview,
}

/// <summary>Where the panel round stands after a verdict.</summary>
public enum PanelStep
{
    /// <summary>Other experts still give their verdict.</summary>
    Waiting,
    /// <summary>All three were clear: the gate is passed.</summary>
    Passed,
    /// <summary>An expert found problems: the work goes back to an agent, and a new panel checks it again.</summary>
    SentBack,
    /// <summary>A human decides: an expert asked for it, or agents failed the panel too often.</summary>
    HumanReview,
}

public sealed record PanelResult(ReviewGate Gate, int Round, PanelStep Step, string? Reason = null);

/// <summary>One expert's verdict in one panel round. Kept for audit; never changed.</summary>
public sealed class PanelVerdict : Entity, IWorkItemPart
{
    public const int ReasonLength = 8000;

    private PanelVerdict() { }

    internal PanelVerdict(Guid workItemId, ReviewGate gate, int round, PanelExpert expert, Guid reviewerId, PanelOutcome outcome, string reason)
    {
        WorkItemId = workItemId;
        Gate = gate;
        Round = round;
        Expert = expert;
        ReviewerId = reviewerId;
        Outcome = outcome;
        Reason = reason;
    }

    public Guid WorkItemId { get; private set; }
    public ReviewGate Gate { get; private set; }

    /// <summary>The panel round on this work item, counted over all gates.</summary>
    public int Round { get; private set; }

    public PanelExpert Expert { get; private set; }
    public Guid ReviewerId { get; private set; }
    public PanelOutcome Outcome { get; private set; }
    public string Reason { get; private set; } = "";
}
