using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Build.Commands.AddTask;
using Fdd.Core.Features.Build.Commands.SubmitForReview;
using Fdd.Core.Features.Build.Commands.UpdateTask;
using Fdd.Core.Features.Build.Queries.GetBuild;
using Fdd.Core.Features.Review.Commands.ConfirmCompletion;
using Fdd.Core.Features.Review.Commands.RecordReviewVerdict;
using Fdd.Core.Features.Review.Commands.ReturnToBuild;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class BuildTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "get_build", Title = "Where a build stands", ReadOnly = true, Idempotent = true)]
    [Description(
        "Where the build of a feature stands: the reference commit messages must carry (ref, e.g. FDD-1a2b3c4d), the " +
        "tasks with progress, the code review state, the builder's summary for the reviewer, how the code differs from the " +
        "design (asBuilt), in review what changed in the write-up since its approval (changesSinceApproval), whether it can be " +
        "completed, and its schema changes.")]
    public async Task<CallToolResult> GetBuild(
        [Description("The work item id.")] Guid workItemId,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetBuildQuery(workItemId), ct));

    [McpServerTool(Name = "update_task", Title = "Record progress on a task", Idempotent = true)]
    [Description("Records progress on one build task: 'todo', 'in-progress', 'done' or 'skipped'. Developers only.")]
    public async Task<CallToolResult> UpdateTask(
        [Description("The work item id.")] Guid workItemId,
        [Description("The task id, from get_build.")] Guid taskId,
        [Description("'todo', 'in-progress', 'done' or 'skipped'.")] string status,
        CancellationToken ct = default)
    {
        WorkItemTaskStatus? parsed = status?.Trim().ToLowerInvariant() switch
        {
            "todo" => WorkItemTaskStatus.Todo,
            "in-progress" or "inprogress" or "in progress" => WorkItemTaskStatus.InProgress,
            "done" => WorkItemTaskStatus.Done,
            "skipped" or "skip" => WorkItemTaskStatus.Skipped,
            _ => null,
        };
        if (parsed is null)
            return ToolResults.Fail(Error.Invalid("The status is 'todo', 'in-progress', 'done' or 'skipped'."));

        var updated = await dispatcher.Send(new UpdateTaskCommand(workItemId, taskId, parsed.Value), ct);
        return updated.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBuildQuery(workItemId), ct)) : ToolResults.Fail(updated.Error);
    }

    [McpServerTool(Name = "add_task", Title = "Add a task to a build")]
    [Description("Adds a task found during the build, after the others. Developers only.")]
    public async Task<CallToolResult> AddTask(
        [Description("The work item id.")] Guid workItemId,
        [Description("The task, as a small checkable step.")] string title,
        CancellationToken ct = default)
    {
        var added = await dispatcher.Send(new AddTaskCommand(workItemId, title), ct);
        return added.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBuildQuery(workItemId), ct)) : ToolResults.Fail(added.Error);
    }

    [McpServerTool(Name = "submit_for_review", Title = "Send the built code for review")]
    [Description(
        "When every task is done or skipped, sends the built code for review by a fresh agent (when the project reviews " +
        "code before completion). The summary tells the reviewer what changed and where. The code may differ from the design: " +
        "before this call, correct the feature file so it describes the code that was built, and give the differences in " +
        "asBuilt. The reviewer checks them. Developers only.")]
    public async Task<CallToolResult> SubmitForReview(
        [Description("The work item id.")] Guid workItemId,
        [Description("What changed and where, for the reviewer.")] string summary,
        [Description("Each difference between the code and the analysis or the design, with its reason, over the whole feature; or 'none'.")] string asBuilt,
        [Description("The schema changes as built, only when they differ from the recorded ones: they replace the unapplied ones. Omit to keep them.")] SchemaChangeArg[]? schemaChanges = null,
        [Description("The whole content of the feature file as it is now, so the reviewers get what changed since the approval. An agent must give it.")] string? featureFile = null,
        CancellationToken ct = default)
    {
        var changes = DesignTools.ParseSchemaChanges(schemaChanges);
        if (!changes.IsSuccess)
            return ToolResults.Fail(changes.Error);
        var submitted = await dispatcher.Send(new SubmitForReviewCommand(workItemId, summary, asBuilt, changes.Value, featureFile), ct);
        return submitted.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBuildQuery(workItemId), ct)) : ToolResults.Fail(submitted.Error);
    }

    [McpServerTool(Name = "record_review_verdict", Title = "Record the code review's verdict")]
    [Description(
        "The verdict of /review, after its findings are recorded with record_findings (source 'review'): 'pass', or " +
        "'changes' with what must change, which sends the feature back to build. Someone other than the builder. " +
        "Developers only.")]
    public async Task<CallToolResult> RecordReviewVerdict(
        [Description("The work item id.")] Guid workItemId,
        [Description("'pass' or 'changes'.")] string verdict,
        [Description("What must change. Required with 'changes'.")] string? reason = null,
        CancellationToken ct = default)
    {
        bool? passed = verdict?.Trim().ToLowerInvariant() switch
        {
            "pass" or "passed" or "approve" => true,
            "changes" or "changes requested" or "reject" => false,
            _ => null,
        };
        if (passed is null)
            return ToolResults.Fail(Error.Invalid("The verdict is 'pass' or 'changes'."));

        var recorded = await dispatcher.Send(new RecordReviewVerdictCommand(workItemId, passed.Value, reason), ct);
        return recorded.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBuildQuery(workItemId), ct)) : ToolResults.Fail(recorded.Error);
    }

    [McpServerTool(Name = "return_to_build", Title = "Send reviewed code back to build")]
    [Description(
        "Sends a feature whose code review passed back to build, because its code conflicts with the code it must join, " +
        "or the tests fail there. It counts as a review that asked for changes. Developers only.")]
    public async Task<CallToolResult> ReturnToBuild(
        [Description("The work item id.")] Guid workItemId,
        [Description("What failed and what must change.")] string reason,
        CancellationToken ct = default)
    {
        var returned = await dispatcher.Send(new ReturnToBuildCommand(workItemId, reason), ct);
        return returned.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBuildQuery(workItemId), ct)) : ToolResults.Fail(returned.Error);
    }

    [McpServerTool(Name = "complete_feature", Title = "Confirm a feature is done", Destructive = true)]
    [Description(
        "Only when a developer confirms the feature is done, or an agent when agents.complete-feature is on or a human approved the result: the definition of done is met and, when the project " +
        "requires it, the code review passed. Review findings of minor severity or worse must be closed first " +
        "(dismiss_finding: fixed, or dismissed with a reason). Archives the feature file's final content, makes the owners' proposed " +
        "decisions and notes for it active, and returns the file to delete from the repo and any schema changes not " +
        "yet applied to the real database. Developers only.")]
    public async Task<CallToolResult> CompleteFeature(
        [Description("The work item id.")] Guid workItemId,
        [Description("The feature file's final content, archived when the file leaves the repo. It describes the code that was built.")] string finalContent,
        [Description("Each difference between the code and the analysis or the design, with its reason; or 'none'. Required when the code was not submitted for a review. After a review, give the whole list again only when a fix changed it.")] string? asBuilt = null,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Send(new ConfirmCompletionCommand(workItemId, finalContent, asBuilt), ct));
}
