using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Panel.Commands.RecordPanelVerdict;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;
using Fdd.Core.Features.WorkItems.Commands.RecordHandoff;
using Fdd.Core.Features.WorkItems.Commands.ReleaseJob;
using Fdd.Core.Features.WorkItems.Queries.FindNextJob;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class QueueTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "session_start", Title = "What is waiting for me", ReadOnly = true, Idempotent = true)]
    [Description(
        "The session start check. Call it once, first, when you answer the first message of a conversation (whatever " +
        "the message asks), and again only when the user asks what is waiting. Lists what is waiting for the person you " +
        "act as: approvals, questions to answer, blocked features, drafts, and the analysis, design, build, review and " +
        "bug work for their roles, each with a note. Tell the user in a few lines, then answer their message.")]
    public async Task<CallToolResult> SessionStart(CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new ListSessionStartQuery(), ct));

    [McpServerTool(Name = "next_job", Title = "Take the next job from the AI queue")]
    [Description(
        "Finds the most urgent job you may do and claims it: first a job you already claim, then code reviews, bug " +
        "fixes, builds, bug assessments, designs and analyses. An agent gets only the steps the project allows agents, and " +
        "with agents.complete-feature also the job 'complete': an agent's build that passed its review. At a review gate " +
        "(approval, analysis confirmation, design review, code review) an agent gets a panel job instead: " +
        "'panel-security', 'panel-hosting' or 'panel-coding'. A feature whose approval an agent wrote and that was " +
        "rejected gives the job 'revise'. " +
        "Returns the claim and the skill that does the job (for example 'build': follow /build with the work item id), " +
        "or job null when nothing waits for you. Used by an agent that works alone (the agent-work skill). Developers only.")]
    public async Task<CallToolResult> NextJob(
        [Description("Work item ids to pass over, for example the jobs that a runner already works on. Optional.")] Guid[]? skip = null,
        [Description("True: only jobs on features of the approved vision (used by fdd agent loop). Default false: an agent gets none of those.")] bool vision = false,
        CancellationToken ct = default)
    {
        var next = await dispatcher.Query(new FindNextJobQuery(vision), ct);
        Error? firstRefusal = null;
        foreach (var job in next.Jobs.Where(j => skip is null || !skip.Contains(j.WorkItemId)))
        {
            // Another agent can take the same job between the look and the claim: then try the next one.
            var claimed = await dispatcher.Send(new ClaimJobCommand(job.WorkItemId, job.Job), ct);
            if (claimed.IsSuccess)
                return ToolResults.Ok(new { job.WorkItemId, job.Title, job.Job, job.Skill, Claim = claimed.Value });
            firstRefusal ??= claimed.Error;
        }
        return firstRefusal is not null
            ? ToolResults.Fail(firstRefusal)
            : ToolResults.Ok(new { Job = (string?)null, Message = "No job waits for you. Stop." });
    }

    [McpServerTool(Name = "claim_job", Title = "Claim a job from the AI queue")]
    [Description(
        "Claims a waiting AI job, so no other developer runs it at the same time: 'analyze' for an accepted feature, " +
        "'design' for an analyzed one, 'build' for a ready design, 'review' for code submitted for " +
        "review (not by its builder when the project blocks self-approval), 'complete' for code that passed its review, 'assess' for a reported bug (or one whose " +
        "fix was partial or failed), 'fix' for an assessed bug. An agent gets panel jobs at review gates and 'revise' " +
        "(see next_job). Claiming starts the build or the assessment. The claim " +
        "expires after a few hours (a project setting); claim again to renew it. Developers only. Returns the job, the " +
        "feature file's path, the approved write-up to put in it if the file is not recorded yet, the gate of a panel " +
        "job, and the hand-offs that the earlier stages left (read them first). For a panel job, gates says for each review " +
        "gate what is recorded: noDecisionRecorded, waiting, passed or problemsFound, and who decided (panel or human).")]
    public async Task<CallToolResult> ClaimJob(
        [Description("The work item id.")] Guid workItemId,
        [Description("The job you expect, e.g. 'review'. When another job is waiting, the claim is refused and nothing changes.")] string? job = null,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Send(new ClaimJobCommand(workItemId, job), ct));

    [McpServerTool(Name = "release_job", Title = "Release a claimed job", Idempotent = true)]
    [Description("Gives up your claim on a job so another developer can take it. The claimant or a project owner.")]
    public async Task<CallToolResult> ReleaseJob(
        [Description("The work item id.")] Guid workItemId,
        CancellationToken ct = default)
    {
        var released = await dispatcher.Send(new ReleaseJobCommand(workItemId), ct);
        return released.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetWorkItemQuery(workItemId), ct))
            : ToolResults.Fail(released.Error);
    }

    [McpServerTool(Name = "record_feature_file", Title = "Record where the feature file is", Idempotent = true)]
    [Description(
        "After you write the feature file into the repo, report its path here (relative to the repo root, under " +
        "docs/features/). The server never writes files; it only records what you report.")]
    public async Task<CallToolResult> RecordFeatureFile(
        [Description("The work item id.")] Guid workItemId,
        [Description("The file's path relative to the repo root, e.g. docs/features/todo/calculate-the-total-1a2b3c4d.md.")] string path,
        CancellationToken ct = default)
    {
        var recorded = await dispatcher.Send(new RecordFeatureFileCommand(workItemId, path), ct);
        return recorded.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetWorkItemQuery(workItemId), ct))
            : ToolResults.Fail(recorded.Error);
    }

    [McpServerTool(Name = "record_handoff", Title = "Leave a hand-off for the next stage")]
    [Description(
        "What your stage leaves for the next one, which starts with a fresh agent that saw none of your work. An agent " +
        "records it before it ends a stage: before save_analysis, save_design, submit_for_review, assess_bug, finish_fix " +
        "or update_feature, which are refused for an agent without one. Write: what you did and why; the decisions and " +
        "the options you did not take; where the work is (branch, commits, files); what is open or a risk; and what the " +
        "next stage must do or check. Do not repeat what the records already hold.")]
    public async Task<CallToolResult> RecordHandoff(
        [Description("The work item id.")] Guid workItemId,
        [Description("The job you did, as claim_job named it, e.g. 'design' or 'build'.")] string job,
        [Description("The hand-off, in Markdown, in ASD-STE100.")] string text,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Send(new RecordHandoffCommand(workItemId, job, text), ct));

    [McpServerTool(Name = "record_panel_verdict", Title = "Give an agent panel verdict")]
    [Description(
        "Your verdict as one expert of the agent panel, in a panel job you claimed ('panel-security', 'panel-hosting' or " +
        "'panel-coding'). outcome: 'clear' (nothing to fix, nothing a human must decide); 'problems' (things the agent " +
        "that did the work can fix: it does the work again, then a new panel checks it); 'humanReview' (in your area, the " +
        "work changes the hosting infrastructure, adds a security risk, or makes a decision that changes the coding " +
        "structure: a human decides). When the third expert gives a verdict, the worst one decides: all clear passes the " +
        "gate. After agents.max-review-rounds rounds in a row with problems, a human decides. The human senior developers " +
        "and project owners are told. Agents only.")]
    public async Task<CallToolResult> RecordPanelVerdict(
        [Description("The work item id.")] Guid workItemId,
        [Description("Your expertise: 'security', 'hosting' or 'coding', as the panel job names it.")] string expert,
        [Description("'clear', 'problems' or 'humanReview'.")] string outcome,
        [Description("What you checked, and each finding with its evidence (file and line, or the part of the write-up). For problems, what must change. For humanReview, what the human must decide and why.")] string reason,
        CancellationToken ct = default)
    {
        if (!Enum.TryParse<PanelExpert>(expert?.Trim(), ignoreCase: true, out var parsedExpert) || int.TryParse(expert, out _)
            || !WorkItem.Experts.Contains(parsedExpert))
            return ToolResults.Fail(Error.Invalid("The expert is 'security', 'hosting' or 'coding'."));
        if (!Enum.TryParse<PanelOutcome>(outcome?.Trim().Replace("-", "").Replace("_", ""), ignoreCase: true, out var parsedOutcome) || int.TryParse(outcome, out _))
            return ToolResults.Fail(Error.Invalid("The outcome is 'clear', 'problems' or 'humanReview'."));
        return ToolResults.From(await dispatcher.Send(new RecordPanelVerdictCommand(workItemId, parsedExpert, parsedOutcome, reason), ct));
    }
}
