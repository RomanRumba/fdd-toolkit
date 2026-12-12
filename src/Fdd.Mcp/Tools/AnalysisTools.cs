using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;
using Fdd.Core.Features.Analysis.Commands.DismissFinding;
using Fdd.Core.Features.Analysis.Commands.RecordFindings;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Analysis.Commands.SetCoreFlag;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

public sealed record RequirementArg(
    [property: Description("'functional' or 'non-functional'.")] string Kind,
    [property: Description("The requirement, in one sentence.")] string Text);

public sealed record SchemaChangeArg(
    [property: Description("The class (table) changed, from search_classes; omit for a new table.")] Guid? ClassId,
    [property: Description("The change, e.g. 'Add nullable column Order.DiscountRate decimal(5,2)'.")] string Description,
    [property: Description("'none', 'small', 'medium' or 'large', as defined in docs/db-overview.md.")] string Impact);

public sealed record DependencyArg(
    [property: Description("The work item this one builds on.")] Guid WorkItemId,
    [property: Description("Why, e.g. 'uses its pending column Customer.Tier'.")] string? Reason);

public sealed record FindingArg(
    [property: Description("'info', 'minor', 'major' or 'critical'.")] string Severity,
    [property: Description("What is wrong or missing, in one or two sentences.")] string Text,
    [property: Description("Where the evidence is: for code, a file and line or a commit; otherwise a feature file section, a class entry id, or a setup document and heading.")] string Evidence);

[McpServerToolType]
public sealed class AnalysisTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "record_findings", Title = "Record findings on a work item")]
    [Description(
        "Records the findings of a fresh-context check as comments, each with a severity and a reference to its " +
        "evidence: 'criticize' for a check of the analysis, 'review' for a check of built code. Findings never change " +
        "anything else; a developer decides what to do with them. Developers only.")]
    public async Task<CallToolResult> RecordFindings(
        [Description("The work item id.")] Guid workItemId,
        [Description("'criticize' or 'review'.")] string source,
        [Description("The findings.")] FindingArg[] findings,
        CancellationToken ct = default)
    {
        var problems = new List<string>();
        CommentSource? parsedSource = source?.Trim().ToLowerInvariant() switch
        {
            "criticize" => CommentSource.Criticize,
            "review" => CommentSource.Review,
            _ => null,
        };
        if (parsedSource is null)
            problems.Add("The source is 'criticize' or 'review'.");
        var parsed = (findings ?? []).Select(f => new FindingInput(
            Parse<FindingSeverity>(f.Severity, "severity", "'info', 'minor', 'major' or 'critical'", problems),
            f.Text ?? "", f.Evidence ?? "")).ToList();
        if (problems.Count > 0)
            return ToolResults.Fail(Error.Invalid(string.Join(" ", problems.Distinct())));

        var recorded = await dispatcher.Send(new RecordFindingsCommand(workItemId, parsedSource!.Value, parsed), ct);
        return recorded.IsSuccess ? ToolResults.Ok(new { findingIds = recorded.Value }) : ToolResults.Fail(recorded.Error);
    }

    [McpServerTool(Name = "dismiss_finding", Title = "Close a finding (dismissed or fixed)")]
    [Description(
        "Closes a finding, so it no longer counts as open: dismissed when the developer decided not to act on it (only " +
        "when they say so), or fixed (fixed: true) when the change was made. The reason, or what was changed, is added " +
        "to the thread. Developers only.")]
    public async Task<CallToolResult> DismissFinding(
        [Description("The work item id.")] Guid workItemId,
        [Description("The finding's comment id, from list_comments.")] Guid findingId,
        [Description("Why it is dismissed, or what was changed to fix it.")] string reason,
        [Description("True when the finding was fixed, not dismissed.")] bool @fixed = false,
        CancellationToken ct = default)
    {
        var closed = await dispatcher.Send(new DismissFindingCommand(workItemId, findingId, reason, @fixed), ct);
        return closed.IsSuccess ? ToolResults.Ok(new { findingId, closed = @fixed ? "fixed" : "dismissed" }) : ToolResults.Fail(closed.Error);
    }

    [McpServerTool(Name = "save_analysis", Title = "Save the analysis of a feature")]
    [Description(
        "Saves the structured result of /analyze, replacing any earlier analysis: requirements, the classes touched and " +
        "the owner (one of them), proposed schema changes with their impact, work items this one builds on (for example " +
        "their pending schema changes), difficulty, and the core system likelihood with reasons. Above the high cutoff " +
        "the feature is flagged as core, below the low cutoff cleared, in between a developer decides. When the project " +
        "requires confirmation, the analysis waits for confirm_analysis. Developers only. The narrative and diagrams " +
        "belong in the feature file, not here.")]
    public async Task<CallToolResult> SaveAnalysis(
        [Description("The work item id.")] Guid workItemId,
        [Description("Functional and non-functional requirements.")] RequirementArg[] requirements,
        [Description("The primary class owner, from search_classes.")] Guid ownerClassId,
        [Description("Every class the feature touches, including the owner.")] Guid[] touchedClassIds,
        [Description("'low', 'medium' or 'hard'.")] string difficulty,
        [Description("0 to 1: how likely the feature touches the core system.")] double coreLikelihood,
        [Description("The signals behind the likelihood: classes changed and their dependents, schema impact, past decisions, the definition of core.")] string coreReasons,
        [Description("Proposed changes to the real database.")] SchemaChangeArg[]? schemaChanges = null,
        [Description("Work items this one builds on.")] DependencyArg[]? dependsOn = null,
        [Description("When the likelihood is between the core cutoffs (core.low-cutoff and core.high-cutoff), the developer's decision whether it touches the core system, if they gave it. Then no separate confirmation is needed for it.")] bool? touchesCoreSystem = null,
        CancellationToken ct = default)
    {
        var problems = new List<string>();
        var parsedRequirements = (requirements ?? []).Select(r => new RequirementInput(
            ParseRequirementKind(r.Kind, problems), r.Text ?? "")).ToList();
        var parsedChanges = (schemaChanges ?? []).Select(s => new ProposedSchemaChange(
            s.ClassId, s.Description ?? "", Parse<SchemaImpact>(s.Impact, "impact", "'none', 'small', 'medium' or 'large'", problems))).ToList();
        var parsedDifficulty = Parse<Difficulty>(difficulty, "difficulty", "'low', 'medium' or 'hard'", problems);
        if (problems.Count > 0)
            return ToolResults.Fail(Error.Invalid(string.Join(" ", problems.Distinct())));

        var saved = await dispatcher.Send(new SaveAnalysisCommand(
            workItemId, parsedRequirements, ownerClassId, touchedClassIds ?? [], parsedChanges,
            (dependsOn ?? []).Select(d => new DependencyInput(d.WorkItemId, d.Reason)).ToList(),
            parsedDifficulty, coreLikelihood, coreReasons, touchesCoreSystem), ct);
        return ToolResults.From(saved);
    }

    [McpServerTool(Name = "confirm_analysis", Title = "Confirm a feature's analysis")]
    [Description(
        "A developer confirms a saved analysis: its proposed schema changes and owner count from now on, and the " +
        "feature is analyzed. When get_analysis shows core.needsConfirmation, also pass whether the feature touches " +
        "the core system. Only after the developer has reviewed the analysis. Developers only.")]
    public async Task<CallToolResult> ConfirmAnalysis(
        [Description("The work item id.")] Guid workItemId,
        [Description("Whether it touches the core system; required when the likelihood was between the cutoffs.")] bool? touchesCoreSystem = null,
        CancellationToken ct = default)
    {
        var confirmed = await dispatcher.Send(new ConfirmAnalysisCommand(workItemId, touchesCoreSystem), ct);
        return confirmed.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetAnalysisQuery(workItemId), ct))
            : ToolResults.Fail(confirmed.Error);
    }

    [McpServerTool(Name = "set_core_flag", Title = "Set whether a feature touches the core")]
    [Description(
        "Overrides the core system flag at any time, with a reason. The likelihood and its reasons are kept so the call " +
        "can be audited, and the change is recorded as a comment. Developers only.")]
    public async Task<CallToolResult> SetCoreFlag(
        [Description("The work item id.")] Guid workItemId,
        [Description("True if it touches the core system.")] bool touchesCoreSystem,
        [Description("Why.")] string reason,
        CancellationToken ct = default)
    {
        var set = await dispatcher.Send(new SetCoreFlagCommand(workItemId, touchesCoreSystem, reason), ct);
        return set.IsSuccess
            ? ToolResults.From(await dispatcher.Query(new GetAnalysisQuery(workItemId), ct))
            : ToolResults.Fail(set.Error);
    }

    [McpServerTool(Name = "get_analysis", Title = "Get a feature's analysis", ReadOnly = true, Idempotent = true)]
    [Description(
        "The structured analysis of a feature: requirements, owner and touched classes, schema changes and their status, " +
        "dependencies, schema impact, difficulty, the core assessment, and whether it waits for confirmation or is stale.")]
    public async Task<CallToolResult> GetAnalysis(
        [Description("The work item id.")] Guid workItemId,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetAnalysisQuery(workItemId), ct));

    private static RequirementKind ParseRequirementKind(string? kind, List<string> problems)
    {
        switch (kind?.Trim().ToLowerInvariant())
        {
            case "functional":
                return RequirementKind.Functional;
            case "non-functional" or "nonfunctional" or "non functional":
                return RequirementKind.NonFunctional;
            default:
                problems.Add("A requirement's kind is 'functional' or 'non-functional'.");
                return RequirementKind.Functional;
        }
    }

    private static T Parse<T>(string? value, string what, string allowed, List<string> problems) where T : struct, Enum
    {
        if (Enum.TryParse<T>(value?.Trim(), ignoreCase: true, out var parsed) && !int.TryParse(value, out _))
            return parsed;
        problems.Add($"The {what} is {allowed}.");
        return default;
    }
}
