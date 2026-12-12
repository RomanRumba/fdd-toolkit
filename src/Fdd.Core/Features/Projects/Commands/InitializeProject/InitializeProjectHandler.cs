using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Projects.Commands.InitializeProject;

internal sealed class InitializeProjectHandler(FddDbContext db)
    : ICommandHandler<InitializeProjectCommand, Result<InitializedProject>>
{
    public async Task<Result<InitializedProject>> Handle(InitializeProjectCommand command, CancellationToken ct)
    {
        var name = command.ProjectName.Trim();
        if (await db.Projects.AnyAsync(p => p.Name == name, ct))
            return Error.Conflict($"A project named \"{name}\" already exists in this database.");

        var project = new Project(name);
        var email = command.Email.Trim();
        var person = await db.People.SingleOrDefaultAsync(p => p.Email == email, ct) ?? new Person(command.PersonName, email);
        db.Projects.Add(project);
        if (db.Entry(person).State == EntityState.Detached)
            db.People.Add(person);

        foreach (var roleName in command.Roles.Distinct())
            db.PersonRoles.Add(new PersonRole(project.Id, person.Id, BuiltInRoles.All.Single(r => r.Name == roleName).Id));

        foreach (var (key, value) in Presets.All[command.Preset])
        {
            db.Settings.Add(new Setting(project.Id, key, value));
            db.SettingsHistory.Add(new SettingHistory(project.Id, key, oldValue: null, value, person.Id));
        }

        return new InitializedProject(project.Id, person.Id);
    }
}
