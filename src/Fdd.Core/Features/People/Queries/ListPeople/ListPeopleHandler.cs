using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.People.Queries.ListPeople;

internal sealed class ListPeopleHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<ListPeopleQuery, PeopleList>
{
    public async Task<PeopleList> Handle(ListPeopleQuery query, CancellationToken ct)
    {
        var roles = await db.Roles.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new RoleSummary(r.Id, r.Name))
            .ToListAsync(ct);
        var roleNames = roles.ToDictionary(r => r.Id, r => r.Name);

        var memberships = await (
                from pr in db.PersonRoles.AsNoTracking()
                join p in db.People.AsNoTracking() on pr.PersonId equals p.Id
                where pr.ProjectId == user.ProjectId
                select new { p.Id, p.Name, p.Email, p.Kind, pr.RoleId })
            .ToListAsync(ct);

        var people = memberships
            .GroupBy(m => (m.Id, m.Name, m.Email, m.Kind))
            .Select(g => new PersonSummary(
                g.Key.Id, g.Key.Name, g.Key.Email,
                g.Select(m => roleNames[m.RoleId]).Order().ToList(),
                IsYou: g.Key.Id == user.PersonId,
                IsAgent: g.Key.Kind == Domain.People.PersonKind.Agent))
            .OrderBy(p => p.Name)
            .ToList();

        return new PeopleList(people, roles);
    }
}
