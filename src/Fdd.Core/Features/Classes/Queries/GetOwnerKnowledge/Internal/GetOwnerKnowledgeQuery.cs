using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Classes.Queries.GetOwnerKnowledge;

/// <summary>
/// What an owner agent loads for one class: the rolling summary and members, pinned entries, entries from the
/// knowledge window (a project setting, two weeks by default), and older entries linked to work items that touched
/// the same classes as the current one. If nothing falls inside the window, the most recent few entries instead.
/// Also lists other in-flight work on the class with its proposed decisions, so overlaps are visible.
/// Superseded and discarded entries are left out.
/// </summary>
public sealed record GetOwnerKnowledgeQuery(Guid ClassId, Guid? CurrentWorkItemId = null) : IQuery<Result<ClassKnowledge>>;

public sealed record ClassKnowledge(
    Guid Id,
    string Name,
    ClassOrigin Origin,
    long Version,
    string Summary,
    IReadOnlyList<string> Members,
    int WindowDays,
    bool FellBackToMostRecent,
    IReadOnlyList<KnowledgeEntry> Pinned,
    IReadOnlyList<KnowledgeEntry> Recent,
    IReadOnlyList<KnowledgeEntry> Related,
    IReadOnlyList<InFlightWork> InFlight);

public sealed record KnowledgeEntry(
    Guid Id,
    string Kind,
    string Text,
    string? Reason,
    EntryStatus? Status,
    EntryAuthor Author,
    Guid? WorkItemId,
    bool IsPinned,
    DateTime CreatedAt);

public sealed record InFlightWork(Guid WorkItemId, string Title, WorkItemStatus Status, IReadOnlyList<string> ProposedDecisions);
