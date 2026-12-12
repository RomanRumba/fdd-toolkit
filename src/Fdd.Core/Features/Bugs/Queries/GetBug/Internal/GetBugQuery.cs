using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;

namespace Fdd.Core.Features.Bugs.Queries.GetBug;

/// <summary>Everything about a bug: the latest report, the assessment, the fix, links, and what can happen next.</summary>
public sealed record GetBugQuery(Guid WorkItemId) : IQuery<Result<BugView>>;

public sealed record BugView(
    Guid Id,
    string Ref,
    string Title,
    string Summary,
    WorkItemStatus Status,
    Severity? Severity,
    string? Reporter,
    int? ReportVersion,
    string? Report,
    string? Assessment,
    ClassRef? Owner,
    IReadOnlyList<ClassRef> TouchedClasses,
    IReadOnlyList<SchemaChangeView> SchemaChanges,
    CoreAssessment Core,
    string? FixSummary,
    Guid? RelatedFeatureId,
    IReadOnlyList<ExternalLinkView> ExternalLinks,
    IReadOnlyList<WorkItemStatus> AllowedNextStatuses,
    OpenQuestion? QuestionForReporter = null);

/// <summary>A question to the reporter that is not answered yet; the bug waits for it.</summary>
public sealed record OpenQuestion(string Question, string AskedBy, DateTime AskedAt);

public sealed record ExternalLinkView(string Connection, string ExternalId, string? Url);
