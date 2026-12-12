using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.People.Commands.UpdatePerson;

internal sealed class UpdatePersonHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<UpdatePersonCommand, Result>
{
    public async Task<Result> Handle(UpdatePersonCommand command, CancellationToken ct)
    {
        if (command.PersonId != user.PersonId && !BuiltInRoles.Administrators.Any(user.HasRole))
            return Error.Denied("You can change your own details; changing someone else's needs an admin, the CEO or a project owner.");

        var person = await (
                from p in db.People
                where p.Id == command.PersonId && db.PersonRoles.Any(pr => pr.PersonId == p.Id && pr.ProjectId == user.ProjectId)
                select p)
            .SingleOrDefaultAsync(ct);
        if (person is null)
            return Error.NotFound($"No person {command.PersonId} in this project.");

        // A person's name and email are shared by every project they are in on this server. An admin here must not
        // change what other projects see, so someone who is also elsewhere changes their own name and email. The
        // notification settings are this project's own, so an admin here may change them.
        var changesIdentity = !string.IsNullOrWhiteSpace(command.Name) || !string.IsNullOrWhiteSpace(command.Email);
        if (changesIdentity && person.Id != user.PersonId
            && await db.PersonRoles.AnyAsync(pr => pr.PersonId == person.Id && pr.ProjectId != user.ProjectId, ct))
            return Error.Denied($"{person.Name} is also in other projects on this server, so only they can change their name and email.");

        if (command.Email is { } email && !string.IsNullOrWhiteSpace(email))
        {
            if (!email.Contains('@'))
                return Error.Invalid("That is not a valid email.");
            if (await db.People.AnyAsync(p => p.Email == email.Trim() && p.Id != person.Id, ct))
                return Error.Conflict("Someone else already has that email.");
        }

        person.Update(command.Name, command.Email);
        if (command.NotificationAddress is not null || command.NotifyOnCoreFeatures is not null)
            (await MemberSettingsStore.ForAsync(db, user.ProjectId, person.Id, ct)).Update(command.NotificationAddress, command.NotifyOnCoreFeatures);
        return Result.Ok();
    }
}
