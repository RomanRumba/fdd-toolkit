using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Analysis.Queries.GetAnalysis;

/// <summary>The structured analysis of a feature, as saved by /analyze.</summary>
public sealed record GetAnalysisQuery(Guid WorkItemId) : IQuery<Result<AnalysisView>>;

public sealed record AnalysisView(
    Guid WorkItemId,
    WorkItemStatus Status,
    bool IsAnalyzed,
    bool AwaitingConfirmation,
    bool IsStale,
    Guid? AnalyzedById,
    DateTime? AnalyzedAt,
    IReadOnlyList<RequirementView> Requirements,
    ClassRef? Owner,
    IReadOnlyList<ClassRef> TouchedClasses,
    IReadOnlyList<SchemaChangeView> SchemaChanges,
    IReadOnlyList<DependencyView> DependsOn,
    SchemaImpact? SchemaImpact,
    Difficulty? Difficulty,
    CoreAssessment Core);

public sealed record RequirementView(int Order, RequirementKind Kind, string Text);

public sealed record ClassRef(Guid Id, string Name);

public sealed record SchemaChangeView(
    Guid Id, Guid WorkItemId, string WorkItemTitle, Guid? ClassId, string? ClassName,
    string Description, SchemaImpact Impact, SchemaChangeStatus Status);

public sealed record DependencyView(Guid WorkItemId, string Title, WorkItemStatus Status, string? Reason);

public sealed record CoreAssessment(bool TouchesCoreSystem, bool NeedsConfirmation, double? Likelihood, string? Reasons);
