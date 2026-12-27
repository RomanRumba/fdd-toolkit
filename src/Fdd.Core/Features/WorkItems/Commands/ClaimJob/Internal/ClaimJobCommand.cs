using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.Documents;

namespace Fdd.Core.Features.WorkItems.Commands.ClaimJob;

/// <summary>
/// A developer claims a work item's queued AI job (for now: analysis of an accepted feature), so no one else
/// runs it at the same time. Claiming again renews your own claim. Returns what the agent needs to start:
/// where the feature file goes and, while the file is not recorded yet, the approved write-up to put in it. A bug has
/// no feature file, so for a bug these are empty: the report is read with get_bug.
/// With <paramref name="Job"/>, the claim is refused (and nothing changes) when another job is waiting, so a reviewer
/// never starts or renews a build by mistake.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record ClaimJobCommand(Guid WorkItemId, string? Job = null) : ICommand<Result<ClaimedJob>>;

/// <summary>
/// ChangesSinceApproval: for a panel job on the code, what changed in the write-up since its approval.
/// ExpertInstructions: for a panel job of an expert that the project added, what it checks. Null for a built-in expert.
/// </summary>
public sealed record ClaimedJob(
    Guid WorkItemId,
    string Job,
    DateTime ClaimExpiresAt,
    string? FeatureFilePath,
    bool FileAlreadyRecorded,
    int? DocumentVersion,
    string? DocumentContent,
    ReviewGate? Gate = null,
    IReadOnlyList<Handoff>? Handoffs = null,
    IReadOnlyList<GateDecision>? Gates = null,
    string? ExpertInstructions = null,
    DocumentChanges? ChangesSinceApproval = null);

/// <summary>
/// Where each review gate of the feature stands, so an expert does not assume an approval that nobody gave.
/// DecidedBy: "panel", "human", or null when the gate waits or has no recorded decision.
/// </summary>
public sealed record GateDecision(ReviewGate Gate, GateState State, string? DecidedBy);

public enum GateState { NoDecisionRecorded, Waiting, Passed, ProblemsFound }

/// <summary>What an earlier stage left for the next one (record_handoff).</summary>
public sealed record Handoff(string Job, string? By, DateTime At, string Text);
