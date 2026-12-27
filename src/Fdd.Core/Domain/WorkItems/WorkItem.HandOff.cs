using Fdd.Core.Abstractions;
using Fdd.Core.Settings;

namespace Fdd.Core.Domain.WorkItems;

/// <summary>What agents need from a human before they go on.</summary>
public enum HumanNeed
{
    /// <summary>An agent asked a question. Only a human's comment lets agents go on.</summary>
    Answer,
    /// <summary>Agents could not do the job. A human's comment, or giving the feature to agents again, lets them go on.</summary>
    Look,
}

/// <summary>
/// Work that goes between humans and agents: a human gives a build to agents, agents leave a feature for a human, and a
/// human approves the result that agents built. All of it is on record, so it holds after a restart and on each machine.
/// </summary>
public sealed partial class WorkItem
{
    public const int HumanReasonLength = 2000;

    /// <summary>Agents left the feature for a human, and do not take it until the human acts. Null: they may.</summary>
    public HumanNeed? WaitsForHuman { get; private set; }
    public string? WaitsForHumanReason { get; private set; }

    /// <summary>A human gave the feature to agents: they take it first, also when a human built a part.</summary>
    public DateTime? GivenToAgentsAt { get; private set; }

    /// <summary>A human approved the built and reviewed result, so an agent may complete it when the project does not let agents decide that.</summary>
    public Guid? ResultApprovedById { get; private set; }
    public DateTime? ResultApprovedAt { get; private set; }

    /// <summary>The code is built and its review passed: only the completion is left. Needs approvals loaded.</summary>
    public bool IsBuiltAndReviewed(ProjectSettings settings) =>
        Status == WorkItemStatus.InReview && CodeReviewState(settings) == WorkItems.CodeReviewState.Passed;

    /// <summary>A human built it, or builds it, and did not give it to agents. A claim that ended does not change that.</summary>
    public bool IsHumansBuild(IReadOnlySet<Guid> agentIds)
    {
        if (GivenToAgentsAt is not null || Status is not (WorkItemStatus.InBuild or WorkItemStatus.InReview))
            return false;
        var builder = (Status == WorkItemStatus.InBuild ? ClaimedById : null) ?? SubmittedForReviewById ?? BuildStartedById;
        return builder is { } person && !agentIds.Contains(person);
    }

    /// <summary>Agents leave the feature for a human, with the question or the reason. The one who works on it, or anyone when nobody does.</summary>
    public Result LeaveForHuman(Guid by, HumanNeed need, string reason, DateTime now)
    {
        if (WorkItemTransitions.FinishedStatuses.Contains(Status))
            return Error.Conflict($"The {TypeName} is {Status}.");
        if (string.IsNullOrWhiteSpace(reason))
            return Error.Invalid("Write the exact question, or what the human must look at.");
        if (reason.Trim().Length > HumanReasonLength)
            return Error.Invalid($"Keep it under {HumanReasonLength} characters. Put the details in a comment.");
        if (IsClaimedAt(now) && ClaimedById != by)
            return Error.Conflict("Somebody else works on it now.");

        WaitsForHuman = need;
        WaitsForHumanReason = reason.Trim();
        _comments.Add(new WorkItemComment(Id, CommentSource.Person, by,
            (need == HumanNeed.Answer ? "Question for a human: " : "Left for a human: ") + reason.Trim()));
        ClearClaim();
        return Result.Ok();
    }

    /// <summary>
    /// A human gives an approved feature to agents, who take it next. It ends the human's own claim, or one that expired.
    /// An open question is not passed over: it needs an answer.
    /// </summary>
    public Result GiveToAgents(Guid by, IReadOnlySet<Guid> agentIds, DateTime now)
    {
        if (Type != WorkItemType.Feature || Status is not (WorkItemStatus.Accepted or WorkItemStatus.NeedsClarification or WorkItemStatus.Analyzed
            or WorkItemStatus.InDesign or WorkItemStatus.InBuild or WorkItemStatus.InReview))
            return Error.Conflict($"Only an approved feature that is not finished is given to agents; this {TypeName} is {Status}.");
        if (WaitsForHuman == HumanNeed.Answer)
            return Error.Conflict($"An agent asked: \"{WaitsForHumanReason}\". Answer it first, with a comment.");
        var byAgent = ClaimedById is { } holder && agentIds.Contains(holder);
        if (IsClaimedAt(now) && ClaimedById != by && !byAgent)
            return Error.Conflict("Another person works on it now. They release it, or give it to agents themselves.");

        if (!byAgent)
            ClearClaim();
        HumanActed();
        GivenToAgentsAt = now;
        return Result.Ok();
    }

    /// <summary>A human sent the result of agents back: it is a new order to them, so it is next, and their failed reviews count from here.</summary>
    public void SentBackByHuman(DateTime now)
    {
        HumanActed();
        GivenToAgentsAt = now;
    }

    /// <summary>A human takes the job: it is no longer given to agents, and nothing waits for the human.</summary>
    public void TakenByHuman()
    {
        HumanActed();
        GivenToAgentsAt = null;
    }

    /// <summary>A human answered or acted: agents may go on.</summary>
    public void HumanActed()
    {
        WaitsForHuman = null;
        WaitsForHumanReason = null;
    }

    /// <summary>
    /// A human approves the result: the feature does what it must. The formal completion, and the merge, can then be done by
    /// an agent, also when agents may not decide that a feature is complete. Needs approvals loaded.
    /// </summary>
    public Result ApproveResult(Guid by, ProjectSettings settings, DateTime now)
    {
        if (!IsBuiltAndReviewed(settings))
            return Error.Conflict($"Only a feature that is built, and whose code review passed, has a result to approve; this one is {Status}.");
        ResultApprovedById = by;
        ResultApprovedAt = now;
        HumanActed();
        return Result.Ok();
    }

    /// <summary>The code changes again, so an approval of the result no longer holds.</summary>
    private void ForgetResultApproval()
    {
        ResultApprovedById = null;
        ResultApprovedAt = null;
    }
}
