using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Bugs.Commands.AnswerReporterQuestion;
using Fdd.Core.Features.Bugs.Commands.AskReporter;
using Fdd.Core.Features.Bugs.Commands.AssessBug;
using Fdd.Core.Features.Bugs.Commands.FinishFix;
using Fdd.Core.Features.Bugs.Commands.RecordBugVerdict;
using Fdd.Core.Features.Bugs.Commands.ReportBug;
using Fdd.Core.Features.Bugs.Commands.SaveBugReport;
using Fdd.Core.Features.Bugs.Queries.FindSimilarBugs;
using Fdd.Core.Features.Bugs.Queries.GetBug;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class BugTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "find_similar_bugs", Title = "Find similar bugs", ReadOnly = true, Idempotent = true)]
    [Description("Before reporting a bug: the closest bugs already reported (not cancelled), with status, severity and a rough similarity score.")]
    public async Task<CallToolResult> FindSimilarBugs(
        [Description("What goes wrong, in a sentence or two.")] string description,
        CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new FindSimilarBugsQuery(description), ct));

    [McpServerTool(Name = "report_bug", Title = "Report a bug")]
    [Description(
        "Reports a bug after the interview: a short title saying what goes wrong, a one-line summary, the full report " +
        "(Markdown), and the severity the reporter confirmed ('critical' or 'minor', as defined in the project " +
        "description). Optionally the one feature it concerns, and the tracker item it came from (connection id and " +
        "item id). Bug fixes need no approval. Anyone in the project.")]
    public async Task<CallToolResult> ReportBug(
        [Description("What goes wrong, e.g. 'Total ignores the discount on refunds'.")] string title,
        [Description("One or two sentences.")] string summary,
        [Description("The full report from the interview, in Markdown.")] string report,
        [Description("'critical' or 'minor'.")] string severity,
        [Description("The feature it concerns, if any.")] Guid? relatedFeatureId = null,
        [Description("The tracker connection the bug came from, if any.")] Guid? externalConnectionId = null,
        [Description("The item's id in that tracker.")] string? externalId = null,
        CancellationToken ct = default)
    {
        if (ParseSeverity(severity) is not { } parsed)
            return ToolResults.Fail(Error.Invalid("The severity is 'critical' or 'minor'."));
        var reported = await dispatcher.Send(new ReportBugCommand(title, summary, report, parsed, relatedFeatureId, externalConnectionId, externalId), ct);
        return reported.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBugQuery(reported.Value), ct)) : ToolResults.Fail(reported.Error);
    }

    [McpServerTool(Name = "save_bug_report", Title = "Update a bug report")]
    [Description("Saves a new version of a bug report, e.g. with evidence found later. Send the whole report. The reporter or a developer.")]
    public async Task<CallToolResult> SaveBugReport(
        [Description("The bug's id.")] Guid workItemId,
        [Description("The complete report, in Markdown.")] string report,
        CancellationToken ct = default)
    {
        var saved = await dispatcher.Send(new SaveBugReportCommand(workItemId, report), ct);
        return saved.IsSuccess ? ToolResults.Ok(new { workItemId, version = saved.Value }) : ToolResults.Fail(saved.Error);
    }

    [McpServerTool(Name = "assess_bug", Title = "Record a bug's assessment")]
    [Description(
        "After claiming a bug (claim_job, job 'assess'): records the cause, the severity confirmed, the classes involved " +
        "and their owner, schema changes the fix needs, and how likely the fix touches the core system, with reasons " +
        "(a likely core change notifies the people marked for it). Moves the bug to fixing. Developers only.")]
    public async Task<CallToolResult> AssessBug(
        [Description("The bug's id.")] Guid workItemId,
        [Description("The cause, as far as it is known, and where it is.")] string cause,
        [Description("'critical' or 'minor'.")] string severity,
        [Description("Every class involved.")] Guid[] touchedClassIds,
        [Description("0 to 1: how likely the fix touches the core system.")] double coreLikelihood,
        [Description("Why.")] string coreReasons,
        [Description("The class with the main responsibility, one of the touched classes.")] Guid? ownerClassId = null,
        [Description("Schema changes the fix needs.")] SchemaChangeArg[]? schemaChanges = null,
        CancellationToken ct = default)
    {
        if (ParseSeverity(severity) is not { } parsed)
            return ToolResults.Fail(Error.Invalid("The severity is 'critical' or 'minor'."));
        var changes = new List<ProposedSchemaChange>();
        foreach (var change in schemaChanges ?? [])
        {
            if (!Enum.TryParse<SchemaImpact>(change.Impact?.Trim(), ignoreCase: true, out var impact) || int.TryParse(change.Impact, out _))
                return ToolResults.Fail(Error.Invalid("A schema change's impact is 'none', 'small', 'medium' or 'large'."));
            changes.Add(new ProposedSchemaChange(change.ClassId, change.Description ?? "", impact));
        }

        var assessed = await dispatcher.Send(new AssessBugCommand(workItemId, cause, parsed, ownerClassId, touchedClassIds ?? [],
            changes, coreLikelihood, coreReasons), ct);
        return assessed.IsSuccess
            ? ToolResults.Ok(new { core = assessed.Value, bug = (await dispatcher.Query(new GetBugQuery(workItemId), ct)).Value })
            : ToolResults.Fail(assessed.Error);
    }

    [McpServerTool(Name = "finish_fix", Title = "Hand a fixed bug over for testing")]
    [Description("The fix is committed (with the bug's ref): hands the bug over for testing, with what the fix changed. Developers only.")]
    public async Task<CallToolResult> FinishFix(
        [Description("The bug's id.")] Guid workItemId,
        [Description("What the fix changed, for whoever tests it.")] string summary,
        CancellationToken ct = default)
    {
        var finished = await dispatcher.Send(new FinishFixCommand(workItemId, summary), ct);
        return finished.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBugQuery(workItemId), ct)) : ToolResults.Fail(finished.Error);
    }

    [McpServerTool(Name = "record_bug_verdict", Title = "Record the test verdict on a fix")]
    [Description(
        "After testing a fix: 'verified' (the bug is gone), 'partial' (better, not gone) or 'failed'. Partial and failed " +
        "need notes on what is still wrong and send the bug back to assessment. Only the verdict the reporter or developer " +
        "gave you.")]
    public async Task<CallToolResult> RecordBugVerdict(
        [Description("The bug's id.")] Guid workItemId,
        [Description("'verified', 'partial' or 'failed'.")] string verdict,
        [Description("What was checked, or what is still wrong. Required for partial and failed; always kept as a comment on the bug (list_comments).")] string? notes = null,
        CancellationToken ct = default)
    {
        WorkItemStatus? parsed = verdict?.Trim().ToLowerInvariant() switch
        {
            "verified" or "fixed" => WorkItemStatus.Verified,
            "partial" => WorkItemStatus.Partial,
            "failed" or "not fixed" => WorkItemStatus.Failed,
            _ => null,
        };
        if (parsed is null)
            return ToolResults.Fail(Error.Invalid("The verdict is 'verified', 'partial' or 'failed'."));
        var recorded = await dispatcher.Send(new RecordBugVerdictCommand(workItemId, parsed.Value, notes), ct);
        return recorded.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBugQuery(workItemId), ct)) : ToolResults.Fail(recorded.Error);
    }

    [McpServerTool(Name = "ask_reporter", Title = "Ask a bug's reporter a question")]
    [Description(
        "While assessing or fixing a bug, asks the reporter something only they know: exact steps, the data they used, " +
        "what they expected. The claim is released and the bug leaves the work queue until they answer; the reporter " +
        "sees the question in session_start (and gets a notification if notifications are set up). One open question " +
        "at a time. Ask only what you cannot find out yourself. Developers only.")]
    public async Task<CallToolResult> AskReporter(
        [Description("The bug's id.")] Guid workItemId,
        [Description("The question, in plain words the reporter understands.")] string question,
        CancellationToken ct = default)
    {
        var asked = await dispatcher.Send(new AskReporterCommand(workItemId, question), ct);
        return asked.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBugQuery(workItemId), ct)) : ToolResults.Fail(asked.Error);
    }

    [McpServerTool(Name = "answer_reporter_question", Title = "Answer the open question on a bug")]
    [Description(
        "Records the answer to the open question on a bug (get_bug shows it as questionForReporter), and the bug is " +
        "back in the work queue. The reporter answers; a developer may record an answer the reporter gave another " +
        "way, or withdraw the question by saying why. Only the answer the person gave you, in their words.")]
    public async Task<CallToolResult> AnswerReporterQuestion(
        [Description("The bug's id.")] Guid workItemId,
        [Description("The answer.")] string answer,
        CancellationToken ct = default)
    {
        var answered = await dispatcher.Send(new AnswerReporterQuestionCommand(workItemId, answer), ct);
        return answered.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetBugQuery(workItemId), ct)) : ToolResults.Fail(answered.Error);
    }

    [McpServerTool(Name = "get_bug", Title = "Get a bug", ReadOnly = true, Idempotent = true)]
    [Description("Everything about a bug: ref, status, severity, the latest report, the assessment, the fix summary, schema changes, tracker links, an open question to the reporter, and what can happen next.")]
    public async Task<CallToolResult> GetBug(
        [Description("The bug's id.")] Guid workItemId,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetBugQuery(workItemId), ct));

    private static Severity? ParseSeverity(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "critical" => Severity.Critical,
        "minor" => Severity.Minor,
        _ => null,
    };
}
