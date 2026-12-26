using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Queries.ListSessionStart;

/// <summary>
/// The session start check: what is waiting for the caller right now. Nothing starts an AI agent on its own,
/// so this is where queued AI work and pending decisions surface. Each list is short and holds ids and titles.
/// </summary>
public sealed record ListSessionStartQuery : IQuery<SessionStart>;

/// <param name="AnalyzeNow">The features of WaitingForAnalysis that the agent analyzes now without being asked (analysis.automatic).</param>
public sealed record SessionStart(
    string You,
    IReadOnlyList<string> YourRoles,
    IReadOnlyList<WaitingItem> ApprovalsWaitingForYou,
    IReadOnlyList<WaitingItem> NeedsYourClarification,
    IReadOnlyList<WaitingItem> YourBlockedFeatures,
    IReadOnlyList<WaitingItem> YourDrafts,
    IReadOnlyList<WaitingItem> WaitingForAnalysis,
    IReadOnlyList<WaitingItem> AnalysesToConfirm,
    IReadOnlyList<WaitingItem> FindingsToReview,
    IReadOnlyList<WaitingItem> NotInAFeatureSet,
    IReadOnlyList<WaitingItem> ReadyForDesign,
    IReadOnlyList<WaitingItem> DesignReviewsWaiting,
    IReadOnlyList<WaitingItem> YourDesignsWithChangesRequested,
    IReadOnlyList<WaitingItem> BuildWork,
    IReadOnlyList<WaitingItem> CodeReviewsWaiting,
    IReadOnlyList<WaitingItem> BugWork,
    IReadOnlyList<WaitingItem> YourBugsToVerify,
    IReadOnlyList<WaitingItem> QuestionsForYou,
    IReadOnlyList<WaitingItem> CriticalBugsOpen,
    IReadOnlyList<WaitingItem> ExternalSyncProblems,
    IReadOnlyList<WaitingItem> YourClaims,
    IReadOnlyList<WaitingItem>? EscalatedFromAgents = null,
    IReadOnlyList<WaitingItem>? AgentWorkToConfirm = null,
    IReadOnlyList<WaitingItem>? AgentsAtWork = null,
    IReadOnlyList<WaitingItem>? HumanReviewNeeded = null,
    IReadOnlyList<Guid>? AnalyzeNow = null);

/// <summary>One line in the check. Note says why it is listed, when that is not obvious.</summary>
public sealed record WaitingItem(Guid Id, string Title, string? Note = null);
