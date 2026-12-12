using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Bugs.Queries.FindSimilarBugs;

/// <summary>
/// Before reporting a bug: the closest bugs already reported in this project (not cancelled), by their titles and
/// summaries, with a rough similarity score and their status.
/// </summary>
public sealed record FindSimilarBugsQuery(string Description, int Limit = 5) : IQuery<IReadOnlyList<SimilarBug>>;

public sealed record SimilarBug(Guid Id, string Title, string Summary, WorkItemStatus Status, Severity? Severity, double Score);
