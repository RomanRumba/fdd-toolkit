using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.People.Commands.AssignRole;

internal sealed class AssignRoleHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<AssignRoleCommand, Result>
{
    public async Task<Result> Handle(AssignRoleCommand command, CancellationToken ct)
    {
        if (BuiltInRoles.All.SingleOrDefault(r => r.Name == command.Role) is not { } role)
            return Error.Invalid($"Unknown role \"{command.Role}\". Roles: {string.Join(", ", BuiltInRoles.All.Select(r => r.Name))}.");
        var memberships = await db.PersonRoles.Where(pr => pr.PersonId == command.PersonId && pr.ProjectId == user.ProjectId).ToListAsync(ct);
        if (memberships.Count == 0)
            return Error.NotFound($"No person {command.PersonId} in this project. Add them first.");
        if (memberships.Any(pr => pr.RoleId == role.Id))
            return Result.Ok();

        db.PersonRoles.Add(new PersonRole(user.ProjectId, command.PersonId, role.Id));
        return Result.Ok();
    }
}
