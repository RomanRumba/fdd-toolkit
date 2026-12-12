using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Features.Classes.Commands.AddEntry;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Classes.Commands.ImportDomainModel;
using Fdd.Core.Features.Classes.Commands.MergeClasses;
using Fdd.Core.Features.Classes.Commands.PinEntry;
using Fdd.Core.Features.Classes.Commands.RetireClass;
using Fdd.Core.Features.Classes.Commands.SupersedeDecision;
using Fdd.Core.Features.Classes.Commands.UpdateSummary;
using Fdd.Core.Features.Classes.Queries.GetModelSlice;
using Fdd.Core.Features.Classes.Queries.GetOwnerKnowledge;
using Fdd.Core.Features.Classes.Queries.SearchClasses;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class ClassTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "import_domain_model", Title = "Import the domain model", Idempotent = true)]
    [Description(
        "Reads a Mermaid classDiagram (the content of docs/domain-model.md) into the class records. New classes are " +
        "added, existing ones get their members refreshed and keep their knowledge, classes missing from the diagram " +
        "are reported but never deleted, and relationships are replaced by the diagram's. Returns every class in the " +
        "diagram with its id and version, ready for update_class_summary and add_class_entry. Developers and DBA admins.")]
    public async Task<CallToolResult> ImportDomainModel(
        [Description("The Mermaid text: a classDiagram, or the whole domain-model.md file.")] string mermaid,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Send(new ImportDomainModelCommand(mermaid), ct));

    [McpServerTool(Name = "merge_classes", Title = "Merge one class into another")]
    [Description(
        "Merges a class into another when a table was renamed (import_domain_model then reports the old name as " +
        "missingFromDiagram) or two classes turn out to be one. Its decisions, notes and change log move to the other " +
        "class, a change entry records the merge, and work items that touch or are owned by it point to the other " +
        "class. The merged class is kept for history but no longer listed. Only when a person confirms the merge. " +
        "Developers only.")]
    public async Task<CallToolResult> MergeClasses(
        [Description("The class to merge, e.g. the old name of a renamed table.")] Guid fromClassId,
        [Description("The class it becomes part of, e.g. the new name.")] Guid intoClassId,
        [Description("Why, e.g. \"The table Customers was renamed to Clients.\"")] string reason,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Send(new MergeClassesCommand(fromClassId, intoClassId, reason), ct));

    [McpServerTool(Name = "retire_class", Title = "Retire a class whose table was dropped")]
    [Description(
        "Retires a class whose table was dropped on purpose (import_domain_model reports it in missingFromDiagram), so " +
        "it is no longer listed, chosen as an owner, or reported missing. Its knowledge is kept; if the table comes " +
        "back, the next import revives it. For a renamed table, use merge_classes instead. Only when a person " +
        "confirms the table was dropped. Developers and DBA admins.")]
    public async Task<CallToolResult> RetireClass(
        [Description("The class id.")] Guid classId,
        [Description("Why, e.g. \"The Discount table was dropped; discounts are not sold any more.\"")] string reason,
        CancellationToken ct = default)
    {
        var retired = await dispatcher.Send(new RetireClassCommand(classId, reason), ct);
        return retired.IsSuccess ? ToolResults.Ok(new { classId, retired = true }) : ToolResults.Fail(retired.Error);
    }

    [McpServerTool(Name = "create_class", Title = "Create a class by hand")]
    [Description(
        "Creates a class for code with no table, such as a UI component or a service, so every feature can have an " +
        "owner. Developers only. Returns the class id.")]
    public async Task<CallToolResult> CreateClass(
        [Description("One word, e.g. CheckoutPage or PaymentService.")] string name,
        [Description("What the class is responsible for.")] string? summary = null,
        CancellationToken ct = default)
    {
        var created = await dispatcher.Send(new CreateClassCommand(name, summary), ct);
        return created.IsSuccess ? ToolResults.Ok(new { classId = created.Value, name }) : ToolResults.Fail(created.Error);
    }

    [McpServerTool(Name = "search_classes", Title = "Search classes", ReadOnly = true, Idempotent = true)]
    [Description(
        "Finds classes by name, members and summary, best match first. Use it to find which part of the domain model " +
        "a feature touches before loading anything. With no text, lists classes by name.")]
    public async Task<CallToolResult> SearchClasses(
        [Description("Words to look for, e.g. 'order line discount'.")] string? text = null,
        [Description("How many results, at most 50.")] int limit = 10,
        CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new SearchClassesQuery(text, limit), ct));

    [McpServerTool(Name = "get_model_slice", Title = "Get part of the domain model", ReadOnly = true, Idempotent = true)]
    [Description(
        "Returns the named classes plus their neighbours one or two relationships away, with members and " +
        "relationships, and the same slice as a Mermaid diagram. Load only the part of the model you need.")]
    public async Task<CallToolResult> GetModelSlice(
        [Description("Class names to start from.")] string[] classNames,
        [Description("How far to follow relationships: 0, 1 or 2.")] int hops = 1,
        CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new GetModelSliceQuery(classNames, hops), ct));

    [McpServerTool(Name = "get_class_knowledge", Title = "Load a class owner's knowledge", ReadOnly = true, Idempotent = true)]
    [Description(
        "What a class owner agent loads: the summary (read this first), members, pinned entries, entries from the " +
        "knowledge window, older entries linked to work that touched the same classes as the current work item, and " +
        "other in-flight work on the class with its proposed decisions. Includes the class version for later writes.")]
    public async Task<CallToolResult> GetClassKnowledge(
        [Description("The class id.")] Guid classId,
        [Description("The work item being worked on, to include related older entries.")] Guid? currentWorkItemId = null,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetOwnerKnowledgeQuery(classId, currentWorkItemId), ct));

    [McpServerTool(Name = "add_class_entry", Title = "Add to a class's knowledge")]
    [Description(
        "Adds a decision, note or change log entry to a class. Write a decision or note only when it is not obvious " +
        "from the code, always with its reason; routine changes go in the change log. Entries linked to an unfinished " +
        "work item start as proposed. Developers only.")]
    public async Task<CallToolResult> AddClassEntry(
        [Description("The class id.")] Guid classId,
        [Description("'decision', 'note' or 'change'.")] string kind,
        [Description("The decision, note or change, in one or two sentences.")] string text,
        [Description("Why. Required for decisions and notes.")] string? reason = null,
        [Description("The work item that caused it, if any.")] Guid? workItemId = null,
        [Description("Who writes it: 'owner-agent', 'analyze-agent' or 'developer'.")] string author = "developer",
        [Description("True to pin it, so it is always loaded regardless of age. Pin lasting rules; leave the rest unpinned.")] bool pinned = false,
        CancellationToken ct = default)
    {
        if (!Enum.TryParse<EntryKind>(kind?.Trim(), ignoreCase: true, out var entryKind) || int.TryParse(kind, out _))
            return ToolResults.Fail(Error.Invalid("The kind is 'decision', 'note' or 'change'."));
        EntryAuthor? entryAuthor = author?.Trim().ToLowerInvariant() switch
        {
            "owner-agent" => EntryAuthor.OwnerAgent,
            "analyze-agent" => EntryAuthor.AnalyzeAgent,
            "developer" => EntryAuthor.Developer,
            _ => null,
        };
        if (entryAuthor is null)
            return ToolResults.Fail(Error.Invalid("The author is 'owner-agent', 'analyze-agent' or 'developer'."));

        var added = await dispatcher.Send(new AddEntryCommand(classId, entryKind, text, reason, workItemId, entryAuthor.Value, pinned), ct);
        // Decisions and notes linked to a work item stay proposed until it is done; change log entries have no status.
        var status = entryKind == EntryKind.Change ? null : workItemId is null ? "active" : "proposed";
        return added.IsSuccess ? ToolResults.Ok(new { entryId = added.Value, status, pinned }) : ToolResults.Fail(added.Error);
    }

    [McpServerTool(Name = "pin_class_entry", Title = "Pin or unpin a class entry", Idempotent = true)]
    [Description(
        "Pins an entry so it is always loaded, regardless of age, or unpins it. Pass the class version from " +
        "get_class_knowledge: a change from stale data is refused. Developers only.")]
    public async Task<CallToolResult> PinClassEntry(
        [Description("The entry id.")] Guid entryId,
        [Description("True to pin, false to unpin.")] bool pinned,
        [Description("The class version you read.")] long classVersion,
        CancellationToken ct = default)
    {
        var done = await dispatcher.Send(new PinEntryCommand(entryId, pinned, classVersion), ct);
        return done.IsSuccess ? ToolResults.Ok(new { entryId, pinned }) : ToolResults.Fail(done.Error);
    }

    [McpServerTool(Name = "update_class_summary", Title = "Update a class's summary")]
    [Description(
        "Replaces the rolling summary of a class, which owner agents always read first. Keep it short: what the class " +
        "is for and what matters when changing it. Pass the class version from get_class_knowledge or " +
        "import_domain_model: a write from " +
        "stale data is refused. Developers only.")]
    public async Task<CallToolResult> UpdateClassSummary(
        [Description("The class id.")] Guid classId,
        [Description("The new summary.")] string summary,
        [Description("The class version you read.")] long classVersion,
        CancellationToken ct = default)
    {
        var done = await dispatcher.Send(new UpdateSummaryCommand(classId, summary, classVersion), ct);
        return done.IsSuccess ? ToolResults.Ok(new { classId, updated = true }) : ToolResults.Fail(done.Error);
    }

    [McpServerTool(Name = "supersede_decision", Title = "Replace a class decision")]
    [Description(
        "Replaces an earlier decision on a class with a new one. A decision that contradicts an earlier one must " +
        "supersede it explicitly, and only when a developer has decided so; never settle a conflict on your own. " +
        "Returns the new decision's id.")]
    public async Task<CallToolResult> SupersedeDecision(
        [Description("The decision being replaced.")] Guid decisionId,
        [Description("The new decision.")] string text,
        [Description("Why it replaces the earlier one.")] string reason,
        [Description("The work item that caused it, if any.")] Guid? workItemId = null,
        CancellationToken ct = default)
    {
        var done = await dispatcher.Send(new SupersedeDecisionCommand(decisionId, text, reason, workItemId), ct);
        return done.IsSuccess ? ToolResults.Ok(new { decisionId = done.Value, replaces = decisionId }) : ToolResults.Fail(done.Error);
    }
}
