using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Persistence;

public sealed class FddDbContextTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void The_model_matches_the_migrations()
    {
        using var db = _database.CreateContext();
        Assert.False(db.Database.HasPendingModelChanges(), "Run `dotnet ef migrations add` for the model change.");
    }

    [Fact]
    public async Task The_built_in_roles_are_seeded()
    {
        await using var db = _database.CreateContext();

        var names = await db.Roles.Select(r => r.Name).ToListAsync(Ct);

        Assert.Equal(BuiltInRoles.All.Select(r => r.Name).Order(), names.Order());
    }

    [Fact]
    public async Task A_work_item_and_its_history_round_trip()
    {
        var (projectId, personId) = await SeedProjectAndPerson();
        Guid id;
        await using (var db = _database.CreateContext())
        {
            var feature = WorkItem.CreateFeature(projectId, personId, "Calculate the total of a sale", "Use case…");
            feature.ChangeStatus(WorkItemStatus.WaitingForApproval, personId);
            db.WorkItems.Add(feature);
            await db.SaveChangesAsync(Ct);
            id = feature.Id;
        }

        await using (var db = _database.CreateContext())
        {
            var loaded = await db.WorkItems.Include(w => w.StatusHistory).SingleAsync(w => w.Id == id, Ct);

            Assert.Equal(WorkItemStatus.WaitingForApproval, loaded.Status);
            Assert.Equal(2, loaded.StatusHistory.Count);
            Assert.Equal(DateTimeKind.Utc, loaded.CreatedAt.Kind);
            Assert.Equal(_database.Clock.Now.UtcDateTime, loaded.CreatedAt);
        }
    }

    [Fact]
    public async Task A_child_added_to_a_loaded_aggregate_is_inserted()
    {
        var (projectId, personId) = await SeedProjectAndPerson();
        var feature = WorkItem.CreateFeature(projectId, personId, "Feature", "");
        await using (var db = _database.CreateContext())
        {
            db.WorkItems.Add(feature);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = _database.CreateContext())
        {
            var loaded = await db.WorkItems.Include(w => w.StatusHistory).SingleAsync(w => w.Id == feature.Id, Ct);
            loaded.ChangeStatus(WorkItemStatus.WaitingForApproval, personId);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = _database.CreateContext())
            Assert.Equal(2, await db.WorkItemStatusHistory.CountAsync(h => h.WorkItemId == feature.Id, Ct));
    }

    [Fact]
    public async Task Updates_set_UpdatedAt_and_keep_CreatedAt()
    {
        var (projectId, _) = await SeedProjectAndPerson();
        var cls = ClassProfile.Manual(projectId, "Checkout");
        await using (var db = _database.CreateContext())
        {
            db.ClassProfiles.Add(cls);
            await db.SaveChangesAsync(Ct);
        }

        var created = _database.Clock.Now.UtcDateTime;
        _database.Clock.Now = _database.Clock.Now.AddHours(1);

        await using (var db = _database.CreateContext())
        {
            var loaded = await db.ClassProfiles.SingleAsync(c => c.Id == cls.Id, Ct);
            loaded.UpdateSummary("Handles the sale total.", loaded.Version);
            await db.SaveChangesAsync(Ct);

            Assert.Equal(created, loaded.CreatedAt);
            Assert.Equal(_database.Clock.Now.UtcDateTime, loaded.UpdatedAt);
            Assert.Equal(1, loaded.Version);
        }
    }

    [Fact]
    public async Task A_class_profile_saved_from_stale_data_is_refused()
    {
        var (projectId, _) = await SeedProjectAndPerson();
        var cls = ClassProfile.Manual(projectId, "Checkout");
        await using (var db = _database.CreateContext())
        {
            db.ClassProfiles.Add(cls);
            await db.SaveChangesAsync(Ct);
        }

        await using var first = _database.CreateContext();
        await using var second = _database.CreateContext();
        var a = await first.ClassProfiles.SingleAsync(c => c.Id == cls.Id, Ct);
        var b = await second.ClassProfiles.SingleAsync(c => c.Id == cls.Id, Ct);

        a.UpdateSummary("Agent A's summary", a.Version);
        await first.SaveChangesAsync(Ct);

        b.UpdateSummary("Agent B's summary", b.Version);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Class_names_are_unique_per_project()
    {
        var (projectId, _) = await SeedProjectAndPerson();
        await using var db = _database.CreateContext();
        db.ClassProfiles.Add(ClassProfile.Manual(projectId, "Checkout"));
        db.ClassProfiles.Add(ClassProfile.Manual(projectId, "Checkout"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    private async Task<(Guid ProjectId, Guid PersonId)> SeedProjectAndPerson()
    {
        await using var db = _database.CreateContext();
        var project = new Project($"Project {Guid.NewGuid():N}");
        var person = new Person("Sam Stakeholder", $"{Guid.NewGuid():N}@example.test");
        db.AddRange(project, person);
        await db.SaveChangesAsync(Ct);
        return (project.Id, person.Id);
    }
}
