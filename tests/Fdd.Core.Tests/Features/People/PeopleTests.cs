using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.People.Commands.AddPerson;
using Fdd.Core.Features.People.Commands.AssignRole;
using Fdd.Core.Features.People.Commands.RemoveRole;
using Fdd.Core.Features.People.Commands.UpdatePerson;
using Fdd.Core.Features.People.Queries.ListPeople;

namespace Fdd.Core.Tests.Features.People;

public sealed class PeopleTests : IAsyncLifetime
{
    private CoreTestHost _host = null!;
    private Guid _owner, _dev;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _host.ActAs(_owner);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_project_owner_adds_a_person_with_roles_and_an_address()
    {
        var added = await _host.Send(new AddPersonCommand("Sam Stakeholder", "sam@example.test", [BuiltInRoles.Stakeholder, BuiltInRoles.Ceo], "U012AB3CD"));

        Assert.True(added.IsSuccess, added.ToString());
        var sam = (await _host.Query(new ListPeopleQuery())).People.Single(p => p.Id == added.Value);
        Assert.Equal([BuiltInRoles.Ceo, BuiltInRoles.Stakeholder], sam.Roles);
        Assert.Equal("U012AB3CD", (await Settings(added.Value))?.NotificationAddress);
    }

    [Fact]
    public async Task Someone_also_in_another_project_changes_their_own_name_and_an_admin_here_cannot()
    {
        var (shared, _) = await InAnotherProjectToo("Quinn Shared", "quinn@example.test", "UOTHER");

        var byAdmin = await _host.Send(new UpdatePersonCommand(shared, "Renamed", null, null, null));
        Assert.Equal(ErrorKind.Denied, byAdmin.Error?.Kind);
        Assert.Contains("other projects", byAdmin.Error!.Message);

        (_host.User.PersonId, _host.User.Roles) = (shared, [BuiltInRoles.Stakeholder]); // added by command, so not known to ActAs
        Assert.True((await _host.Send(new UpdatePersonCommand(shared, "Quinn S.", null, null, null))).IsSuccess);
        Assert.Equal("Quinn S.", await _host.Db(db => Task.FromResult(db.People.Single(p => p.Id == shared).Name)));
    }

    [Fact]
    public async Task An_admin_here_sets_a_shared_persons_address_for_this_project_only()
    {
        var (shared, other) = await InAnotherProjectToo("Quinn Shared", "quinn@example.test", "UOTHER");

        var byAdmin = await _host.Send(new UpdatePersonCommand(shared, null, null, "UHERE2", true));

        Assert.True(byAdmin.IsSuccess, byAdmin.ToString());
        var here = await Settings(shared);
        Assert.Equal(("UHERE2", true), (here?.NotificationAddress, here?.NotifyOnCoreFeatures));
        var there = await Settings(shared, other);
        Assert.Equal(("UOTHER", false), (there?.NotificationAddress, there?.NotifyOnCoreFeatures));
    }

    [Fact]
    public async Task Adding_someone_known_from_another_project_keeps_their_name_and_gives_this_project_its_own_address()
    {
        var (shared, other) = await InAnotherProjectToo("Quinn Shared", "quinn@example.test", "UOTHER");
        await _host.Db(async db =>
        {
            db.PersonRoles.RemoveRange(db.PersonRoles.Where(pr => pr.PersonId == shared && pr.ProjectId == _host.ProjectId));
            await db.SaveChangesAsync();
        });

        var added = await _host.Send(new AddPersonCommand("Someone Else", "quinn@example.test", [BuiltInRoles.Developer], "UMINE"));

        Assert.Equal(shared, added.Value);
        Assert.Equal("Quinn Shared", await _host.Db(db => Task.FromResult(db.People.Single(p => p.Id == shared).Name)));
        Assert.Equal("UMINE", (await Settings(shared))?.NotificationAddress);
        Assert.Equal("UOTHER", (await Settings(shared, other))?.NotificationAddress);
    }

    /// <summary>
    /// A person in this project who also holds a role in a second project on the same database, with an address in
    /// that other project. Returns the person and the other project.
    /// </summary>
    private async Task<(Guid Person, Guid OtherProject)> InAnotherProjectToo(string name, string email, string otherAddress)
    {
        var id = (await _host.Send(new AddPersonCommand(name, email, [BuiltInRoles.Stakeholder], "UHERE"))).Value;
        var other = new Fdd.Core.Domain.Projects.Project("Other project");
        await _host.Db(async db =>
        {
            db.Projects.Add(other);
            db.PersonRoles.Add(new PersonRole(other.Id, id, CoreTestHost.RoleId(BuiltInRoles.Stakeholder)));
            var settings = new MemberSettings(other.Id, id);
            settings.Update(otherAddress, null);
            db.MemberSettings.Add(settings);
            await db.SaveChangesAsync();
        });
        return (id, other.Id);
    }

    /// <summary>A person's settings in this project, or in the given one.</summary>
    private Task<MemberSettings?> Settings(Guid person, Guid? project = null) =>
        _host.Db(db => Task.FromResult(db.MemberSettings.SingleOrDefault(m => m.PersonId == person && m.ProjectId == (project ?? _host.ProjectId))));

    [Fact]
    public async Task People_cannot_be_added_twice_or_with_unknown_roles()
    {
        await _host.Send(new AddPersonCommand("Sam", "sam@example.test", [BuiltInRoles.Stakeholder], null));

        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new AddPersonCommand("Sam", "sam@example.test", [BuiltInRoles.Ceo], null))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new AddPersonCommand("Kim", "kim@example.test", ["wizard"], null))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new AddPersonCommand("Kim", "kim@example.test", [], null))).Error?.Kind);
    }

    [Fact]
    public async Task Only_admins_the_ceo_and_project_owners_add_people_and_roles()
    {
        _host.ActAs(_dev);

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new AddPersonCommand("Sam", "sam@example.test", [BuiltInRoles.Stakeholder], null))).Error?.Kind);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new AssignRoleCommand(_dev, BuiltInRoles.ProjectOwner))).Error?.Kind);
    }

    [Fact]
    public async Task Everyone_changes_their_own_details_but_not_others()
    {
        _host.ActAs(_dev);

        Assert.True((await _host.Send(new UpdatePersonCommand(_dev, null, null, "U999", true))).IsSuccess);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new UpdatePersonCommand(_owner, "Hacked", null, null, null))).Error?.Kind);

        var dev = await Settings(_dev);
        Assert.Equal(("U999", true), (dev?.NotificationAddress, dev?.NotifyOnCoreFeatures));
        Assert.Equal("Dana Developer", await _host.Db(db => Task.FromResult(db.People.Single(p => p.Id == _dev).Name)));
    }

    [Fact]
    public async Task An_empty_address_removes_it()
    {
        await _host.Send(new UpdatePersonCommand(_dev, null, null, "U999", null));

        await _host.Send(new UpdatePersonCommand(_dev, null, null, "", null));

        Assert.Null((await Settings(_dev))?.NotificationAddress);
    }

    [Fact]
    public async Task Roles_are_assigned_and_removed_but_a_person_keeps_one()
    {
        Assert.True((await _host.Send(new AssignRoleCommand(_dev, BuiltInRoles.SeniorDeveloper))).IsSuccess);
        Assert.True((await _host.Send(new RemoveRoleCommand(_dev, BuiltInRoles.Developer))).IsSuccess);

        Assert.Equal([BuiltInRoles.SeniorDeveloper], (await _host.Query(new ListPeopleQuery())).People.Single(p => p.Id == _dev).Roles);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new RemoveRoleCommand(_dev, BuiltInRoles.SeniorDeveloper))).Error?.Kind);
    }

    [Fact]
    public async Task The_project_never_loses_its_last_person_who_can_manage_it()
    {
        await _host.Send(new AssignRoleCommand(_owner, BuiltInRoles.Stakeholder));

        var removed = await _host.Send(new RemoveRoleCommand(_owner, BuiltInRoles.ProjectOwner));
        Assert.Equal(ErrorKind.Conflict, removed.Error?.Kind);

        await _host.Send(new AssignRoleCommand(_dev, BuiltInRoles.Ceo));
        Assert.True((await _host.Send(new RemoveRoleCommand(_owner, BuiltInRoles.ProjectOwner))).IsSuccess);
    }
}
