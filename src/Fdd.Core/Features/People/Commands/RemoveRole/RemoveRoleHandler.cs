using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.People.Commands.RemoveRole;

internal sealed class RemoveRoleHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<RemoveRoleCommand, Result>
{
    public async Task<Result> Handle(RemoveRoleCommand command, CancellationToken ct)
    {
        if (BuiltInRoles.All.SingleOrDefault(r => r.Name == command.Role) is not { } role)
            return Error.Invalid($"Unknown role \"{command.Role}\".");
        var memberships = await db.PersonRoles.Where(pr => pr.PersonId == command.PersonId && pr.ProjectId == user.ProjectId).ToListAsync(ct);
        var membership = memberships.SingleOrDefault(pr => pr.RoleId == role.Id);
        if (membership is null)
            return Error.NotFound($"That person does not hold the {command.Role} role here.");
        if (memberships.Count == 1)
            return Error.Conflict("That is their only role. A person in the project keeps at least one.");

        if (BuiltInRoles.Administrators.Contains(role.Name))
        {
            var adminRoleIds = BuiltInRoles.All.Where(r => BuiltInRoles.Administrators.Contains(r.Name)).Select(r => r.Id).ToList();
            var someoneElse = await db.PersonRoles.AnyAsync(pr => pr.ProjectId == user.ProjectId && adminRoleIds.Contains(pr.RoleId)
                && pr.Id != membership.Id, ct);
            if (!someoneElse)
                return Error.Conflict("Nobody could manage people, roles and settings after this. Give someone else that ability first.");
        }

        db.PersonRoles.Remove(membership);
        return Result.Ok();
    }
}
