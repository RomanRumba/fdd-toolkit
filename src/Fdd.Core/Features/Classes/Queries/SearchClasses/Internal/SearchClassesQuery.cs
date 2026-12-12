using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;

namespace Fdd.Core.Features.Classes.Queries.SearchClasses;

/// <summary>
/// Finds classes by name and summary, so the agent can find the affected part of the domain model without loading
/// all of it. With no text, lists classes by name.
/// </summary>
public sealed record SearchClassesQuery(string? Text, int Limit = 10) : IQuery<IReadOnlyList<ClassMatch>>;

public sealed record ClassMatch(Guid Id, string Name, ClassOrigin Origin, string Summary, double Score);
