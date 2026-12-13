using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.People.Commands.AddPerson;

internal sealed class AddPersonHandler(FddDbContext db, ICurrentUser user) : ICommandHandler<AddPersonCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(AddPersonCommand command, CancellationToken ct)
    {
        if (command.Roles.FirstOrDefault(r => !BuiltInRoles.All.Any(b => b.Name == r)) is { } unknown)
            return Error.Invalid($"Unknown role \"{unknown}\". Roles: {string.Join(", ", BuiltInRoles.All.Select(r => r.Name))}.");

        var email = command.Email.Trim();
        var person = await db.People.SingleOrDefaultAsync(p => p.Email == email, ct);
        if (person is not null && await db.PersonRoles.AnyAsync(pr => pr.PersonId == person.Id && pr.ProjectId == user.ProjectId, ct))
            return Error.Conflict($"{person.Name} <{email}> is already in this project. Assign roles instead.");

        if (person is not null && person.IsAgent != command.Agent)
            return Error.Conflict(person.IsAgent
                ? $"{email} belongs to an agent on this server. Use another email for a human."
                : $"{email} belongs to a human on this server. Give the agent an email of its own.");

        if (person is null)
        {
            person = new Person(command.Name, email, command.Agent ? PersonKind.Agent : PersonKind.Human);
            db.People.Add(person);
        }
        // Someone who already exists (in another project on this server) is linked as they are: their name and email
        // are shared with that project, and only they change them (update_person). The address is this project's own.
        if (command.NotificationAddress is not null)
            (await MemberSettingsStore.ForAsync(db, user.ProjectId, person.Id, ct)).Update(command.NotificationAddress, null);

        foreach (var role in command.Roles.Distinct())
            db.PersonRoles.Add(new PersonRole(user.ProjectId, person.Id, BuiltInRoles.All.Single(r => r.Name == role).Id));
        return person.Id;
    }
}
