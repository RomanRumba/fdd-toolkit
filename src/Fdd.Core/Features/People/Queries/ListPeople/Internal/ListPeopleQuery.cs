using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.People.Queries.ListPeople;

/// <summary>
/// The people in the current project with their roles, and every role. Gives the ids needed to name
/// approvers, by person or by role. The caller is marked, so this also answers "who am I".
/// </summary>
public sealed record ListPeopleQuery : IQuery<PeopleList>;

public sealed record PeopleList(IReadOnlyList<PersonSummary> People, IReadOnlyList<RoleSummary> Roles);

public sealed record PersonSummary(Guid Id, string Name, string Email, IReadOnlyList<string> Roles, bool IsYou, bool IsAgent = false);

public sealed record RoleSummary(Guid Id, string Name);
