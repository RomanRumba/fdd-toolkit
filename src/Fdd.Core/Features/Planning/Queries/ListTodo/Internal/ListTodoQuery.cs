using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;

namespace Fdd.Core.Features.Planning.Queries.ListTodo;

/// <summary>
/// /plan: the features ready to prioritize, in priority order (unprioritized last), each with its /analyze
/// estimate. Also what is not ready yet, so stakeholders know what is coming.
/// </summary>
public sealed record ListTodoQuery : IQuery<PlanList>;

public sealed record PlanList(
    IReadOnlyList<TodoItem> Ready,
    IReadOnlyList<WaitingItem> AwaitingConfirmation,
    int NotAnalyzedYet);

public sealed record TodoItem(
    Guid Id,
    string Title,
    int? Priority,
    Difficulty? Difficulty,
    SchemaImpact? SchemaImpact,
    string? Owner,
    bool TouchesCoreSystem,
    int OpenFindings,
    IReadOnlyList<TodoDependency> DependsOn,
    string? FeatureFilePath);

/// <summary>A feature this one builds on. Planned is true when it is in the list too, with its priority.</summary>
public sealed record TodoDependency(Guid WorkItemId, string Title, WorkItemStatus Status, int? Priority);
