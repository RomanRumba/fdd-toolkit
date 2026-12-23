using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.CancelWorkItem;
using Fdd.Core.Features.WorkItems.Queries.ListComments;
using Fdd.Core.Features.WorkItems.Queries.SearchWorkItems;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.HandOverDraft;
using Fdd.Core.Features.WorkItems.Commands.RequestClarification;
using Fdd.Core.Features.WorkItems.Commands.ResolveClarification;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Commands.UpdateFeature;
using Fdd.Core.Features.WorkItems.Queries.FindSimilarRejected;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class WorkItemTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "create_feature", Title = "Create a draft feature")]
    [Description(
        "Creates a draft feature from a stakeholder's short, high-level description. " +
        "Name it as an action, a result and an object, e.g. 'calculate the total of a sale'; " +
        "it should be small enough to build in about two weeks. To reopen a completed feature, create a new one linked " +
        "to it with relatedFeatureId; the archived one is never revived. Stakeholders and project owners; senior " +
        "developers too, for features derived from the domain model (/features-list), which stakeholders still approve. " +
        "Returns the new work item.")]
    public async Task<CallToolResult> CreateFeature(
        [Description("Short title: an action, a result and an object.")] string title,
        [Description("The stakeholder's description of the feature.")] string description,
        [Description("An earlier feature this one continues or reopens.")] Guid? relatedFeatureId = null,
        [Description("The number of the criterion of the approved vision that this feature helps to meet. An agent must give it while there is an approved vision.")] int? visionCriterion = null,
        CancellationToken ct = default)
    {
        var created = await dispatcher.Send(new CreateFeatureCommand(title, description, relatedFeatureId, visionCriterion), ct);
        return created.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetWorkItemQuery(created.Value), ct))
            : ToolResults.Fail(created.Error);
    }

    [McpServerTool(Name = "submit_feature", Title = "Submit a feature for approval")]
    [Description(
        "Sends a draft feature for approval and names the approvers: people, roles, or both. Every named approver " +
        "must approve (for a role, one person holding it), at least approvals.minimum of them, and nobody approves " +
        "their own feature. When the project needs no approval (approvals.minimum 0, as in solo), submit with no " +
        "approvers and the feature is accepted at once; so is an agent's feature for the approved vision, when " +
        "agents.approve-feature is on. Only the author can submit. Get ids from list_people.")]
    public async Task<CallToolResult> SubmitFeature(
        [Description("The work item id.")] Guid workItemId,
        [Description("Ids of people who must approve.")] Guid[]? approverPersonIds = null,
        [Description("Ids of roles, any holder of which can approve.")] Guid[]? approverRoleIds = null,
        CancellationToken ct = default)
    {
        var approvers = (approverPersonIds ?? []).Select(ApproverRef.Person)
            .Concat((approverRoleIds ?? []).Select(ApproverRef.Role))
            .ToList();

        var submitted = await dispatcher.Send(new SubmitFeatureCommand(workItemId, approvers), ct);
        return submitted.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetWorkItemQuery(workItemId), ct))
            : ToolResults.Fail(submitted.Error);
    }

    [McpServerTool(Name = "update_feature", Title = "Update a submitted feature")]
    [Description(
        "Changes a feature after it was submitted, up to the start of build (after that, a change is a new feature). " +
        "Send the complete revised write-up. All approvals are reset and the same approvers are asked again; " +
        "earlier analysis and design are kept but marked stale. The author or a stakeholder. " +
        "If the result names a fileToRemove, delete that file from the repo.")]
    public async Task<CallToolResult> UpdateFeature(
        [Description("The work item id.")] Guid workItemId,
        [Description("The complete revised write-up, in Markdown.")] string content,
        CancellationToken ct = default) =>
        await WithSummary(workItemId, await dispatcher.Send(new UpdateFeatureCommand(workItemId, content), ct), ct);

    [McpServerTool(Name = "request_clarification", Title = "Send a feature back for clarification")]
    [Description(
        "During analysis, sends an accepted feature back to stakeholders as too vague or unworkable, with a comment " +
        "saying what is unclear. Pass the feature file's current content so it is saved. Developers only. " +
        "If the result names a fileToRemove, delete that file from the repo.")]
    public async Task<CallToolResult> RequestClarification(
        [Description("The work item id.")] Guid workItemId,
        [Description("What needs clarifying, specifically.")] string comment,
        [Description("The feature file's current content, if there is a file.")] string? currentFileContent = null,
        CancellationToken ct = default) =>
        await WithSummary(workItemId, await dispatcher.Send(new RequestClarificationCommand(workItemId, comment, currentFileContent), ct), ct);

    [McpServerTool(Name = "resolve_clarification", Title = "Answer a clarification request")]
    [Description(
        "Answers a clarification request with the complete revised write-up. Set materialChange when the use case " +
        "changed materially compared with the approved version (get_document shows approvedVersion): then the feature " +
        "needs approval again. Otherwise it goes straight back to analysis. The author or a stakeholder.")]
    public async Task<CallToolResult> ResolveClarification(
        [Description("The work item id.")] Guid workItemId,
        [Description("The complete revised write-up, in Markdown.")] string content,
        [Description("True when the use case changed materially and approvers must look again.")] bool materialChange,
        CancellationToken ct = default)
    {
        var resolved = await dispatcher.Send(new ResolveClarificationCommand(workItemId, content, materialChange), ct);
        return resolved.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetWorkItemQuery(workItemId), ct))
            : ToolResults.Fail(resolved.Error);
    }

    [McpServerTool(Name = "cancel_work_item", Title = "Cancel a feature or bug", Destructive = true)]
    [Description(
        "Cancels a feature or bug at any stage before it ends. Only the author or a project owner. Its proposed class " +
        "decisions and notes and its unapplied schema changes are discarded. This is final. " +
        "If the result names a fileToRemove, delete that file from the repo.")]
    public async Task<CallToolResult> CancelWorkItem(
        [Description("The work item id.")] Guid workItemId,
        [Description("Why it is cancelled.")] string reason,
        CancellationToken ct = default) =>
        await WithSummary(workItemId, await dispatcher.Send(new CancelWorkItemCommand(workItemId, reason), ct), ct);

    /// <summary>The work item after the change, plus the file the agent must delete, if any.</summary>
    private async Task<CallToolResult> WithSummary(Guid workItemId, Result<FileToRemove> changed, CancellationToken ct)
    {
        if (!changed.IsSuccess)
            return ToolResults.Fail(changed.Error);
        var summary = await dispatcher.Query(new GetWorkItemQuery(workItemId), ct);
        return summary.IsSuccess
            ? ToolResults.Ok(new { workItem = summary.Value, fileToRemove = changed.Value.Path })
            : ToolResults.Fail(summary.Error);
    }

    [McpServerTool(Name = "find_similar_rejected", Title = "Find similar rejected features", ReadOnly = true, Idempotent = true)]
    [Description(
        "Before creating a feature, checks whether a similar idea was already proposed and rejected. " +
        "Compares the idea with rejected features' titles and descriptions and returns the closest few with a " +
        "rough similarity score and the rejection reason. Read a close match in full with get_document.")]
    public async Task<CallToolResult> FindSimilarRejected(
        [Description("The new idea, in a sentence or two.")] string idea,
        CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new FindSimilarRejectedQuery(idea), ct));

    [McpServerTool(Name = "search_work_items", Title = "Search features and bugs", ReadOnly = true, Idempotent = true)]
    [Description(
        "Finds features and bugs in this project by words in their title and summary, or by ref (e.g. FDD-1a2b3c4d). " +
        "Optionally only one type ('feature' or 'bug'), only some statuses (e.g. 'Completed'), or only the items linked to " +
        "an earlier feature (relatedToId). With no text, the newest first.")]
    public async Task<CallToolResult> SearchWorkItems(
        [Description("Words to look for, or a ref.")] string? text = null,
        [Description("'feature' or 'bug'.")] string? type = null,
        [Description("Statuses to include, e.g. ['Completed', 'Verified']. Leave it out for every status.")] string[]? statuses = null,
        [Description("Only items linked to this earlier feature.")] Guid? relatedToId = null,
        [Description("How many results, at most 50.")] int limit = 10,
        CancellationToken ct = default)
    {
        WorkItemType? parsedType = null;
        if (type is not null)
        {
            if (!Enum.TryParse<WorkItemType>(type.Trim(), ignoreCase: true, out var t) || int.TryParse(type, out _))
                return ToolResults.Fail(Error.Invalid("The type is 'feature' or 'bug'."));
            parsedType = t;
        }
        var parsedStatuses = new List<WorkItemStatus>();
        foreach (var status in statuses ?? [])
        {
            if (!Enum.TryParse<WorkItemStatus>(status?.Trim(), ignoreCase: true, out var s) || int.TryParse(status, out _))
                return ToolResults.Fail(Error.Invalid($"Unknown status \"{status}\". Statuses: {string.Join(", ", Enum.GetNames<WorkItemStatus>())}."));
            parsedStatuses.Add(s);
        }
        return ToolResults.Ok(await dispatcher.Query(new SearchWorkItemsQuery(text, parsedType, parsedStatuses, relatedToId, limit), ct));
    }

    [McpServerTool(Name = "add_comment", Title = "Comment on a work item")]
    [Description("Adds feedback to a work item's comment thread. Comments live in the database, never in the feature file.")]
    public async Task<CallToolResult> AddComment(
        [Description("The work item id.")] Guid workItemId,
        [Description("The comment.")] string body,
        CancellationToken ct = default)
    {
        var added = await dispatcher.Send(new AddCommentCommand(workItemId, body), ct);
        return added.IsSuccess ? ToolResults.Ok(new { commentId = added.Value }) : ToolResults.Fail(added.Error);
    }

    [McpServerTool(Name = "list_comments", Title = "Read a work item's comments", ReadOnly = true, Idempotent = true)]
    [Description("A work item's comment thread, oldest first: stakeholder feedback, clarification requests, findings from reviews, and panel verdicts. Agents do not see the verdicts of a panel round before all three are in.")]
    public async Task<CallToolResult> ListComments(
        [Description("The work item id.")] Guid workItemId,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new ListCommentsQuery(workItemId), ct));

    [McpServerTool(Name = "hand_over_draft", Title = "Hand a draft to another author", Idempotent = true)]
    [Description(
        "Gives a draft feature to another author, who then completes it (/new-feature resumes it), submits it and answers " +
        "questions about it. For example a feature a senior developer derived from the domain model, handed to the " +
        "stakeholder who knows it. The author or a project owner; the new author must be a stakeholder, project owner " +
        "or senior developer. Only drafts.")]
    public async Task<CallToolResult> HandOverDraft(
        [Description("The draft feature's id.")] Guid workItemId,
        [Description("The new author's person id, from list_people.")] Guid personId,
        CancellationToken ct = default)
    {
        var handed = await dispatcher.Send(new HandOverDraftCommand(workItemId, personId), ct);
        return handed.IsSuccess ? ToolResults.Ok(new { workItemId, authorId = personId }) : ToolResults.Fail(handed.Error);
    }

    [McpServerTool(Name = "get_work_item", Title = "Get a work item", ReadOnly = true, Idempotent = true)]
    [Description(
        "A compact summary of a feature or bug: status, author, approval counts and rejections for the current round " +
        "(and the rejections of the round before, after an update), " +
        "the latest and the approved document version, and the statuses it can move to next.")]
    public async Task<CallToolResult> GetWorkItem(
        [Description("The work item id.")] Guid workItemId,
        CancellationToken ct) =>
        ToolResults.From(await dispatcher.Query(new GetWorkItemQuery(workItemId), ct));
}
