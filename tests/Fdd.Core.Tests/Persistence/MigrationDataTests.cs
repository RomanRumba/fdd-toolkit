using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Fdd.Core.Tests.Persistence;

/// <summary>
/// Migrations that move data, run on a database as an older version left it. They run on SQLite, or on the server
/// that FDD_TEST_SQLSERVER or FDD_TEST_POSTGRES names, since each provider has its own migration with its own SQL.
/// </summary>
public sealed class MigrationDataTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Notification_settings_move_from_the_person_to_each_project_they_are_in()
    {
        var server = TestDatabase.NewServerDatabase();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        var options = new DbContextOptionsBuilder<FddDbContext>();
        if (server is null)
        {
            await connection.OpenAsync(Ct);
            options.UseSqlite(connection);
        }
        else
        {
            options.UseFddDatabase(server);
        }
        await using var db = new FddDbContext(options.Options, TimeProvider.System);

        try
        {
            // The database as it was before notification settings moved.
            var migrations = db.Database.GetMigrations().ToList();
            var moving = migrations.FindIndex(m => m.EndsWith("_MemberSettings", StringComparison.Ordinal));
            await db.GetService<IMigrator>().MigrateAsync(migrations[moving - 1], Ct);

            var shop = Guid.CreateVersion7();
            var warehouse = Guid.CreateVersion7();
            var ann = Guid.CreateVersion7();   // in both projects, with an address
            var bob = Guid.CreateVersion7();   // in one project, no address and no core notices: needs no row
            var cleo = Guid.CreateVersion7();  // in one project, core notices but no address
            var stakeholder = BuiltInRoles.All.Single(r => r.Name == BuiltInRoles.Stakeholder).Id;
            var developer = BuiltInRoles.All.Single(r => r.Name == BuiltInRoles.Developer).Id;
            var now = DateTime.UtcNow;

            async Task Project(Guid id, string name) => await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO \"Projects\" (\"Id\", \"Name\", \"CreatedAt\", \"UpdatedAt\") VALUES ({id}, {name}, {now}, {now})", Ct);
            async Task Person(Guid id, string name, string? address, bool core) => await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO \"People\" (\"Id\", \"Name\", \"Email\", \"NotificationAddress\", \"NotifyOnCoreFeatures\", \"CreatedAt\", \"UpdatedAt\") VALUES ({id}, {name}, {name + "@example.test"}, {address}, {core}, {now}, {now})", Ct);
            async Task Role(Guid project, Guid person, Guid role) => await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO \"PersonRoles\" (\"Id\", \"ProjectId\", \"PersonId\", \"RoleId\", \"CreatedAt\", \"UpdatedAt\") VALUES ({Guid.CreateVersion7()}, {project}, {person}, {role}, {now}, {now})", Ct);

            await Project(shop, "Shop");
            await Project(warehouse, "Warehouse");
            await Person(ann, "ann", "U-ANN", false);
            await Person(bob, "bob", null, false);
            await Person(cleo, "cleo", null, true);
            await Role(shop, ann, stakeholder);
            await Role(shop, ann, developer); // two roles in one project: still one row
            await Role(warehouse, ann, stakeholder);
            await Role(shop, bob, stakeholder);
            await Role(shop, cleo, developer);

            await db.Database.MigrateAsync(Ct);

            var rows = (await db.MemberSettings.AsNoTracking().ToListAsync(Ct))
                .Select(m => (m.ProjectId, m.PersonId, m.NotificationAddress, m.NotifyOnCoreFeatures))
                .OrderBy(r => r.PersonId).ThenBy(r => r.ProjectId)
                .ToList();
            Assert.Equal(
                new[] { (shop, ann, (string?)"U-ANN", false), (warehouse, ann, "U-ANN", false), (shop, cleo, null, true) }
                    .OrderBy(r => r.Item2).ThenBy(r => r.Item1),
                rows);
            Assert.All(await db.MemberSettings.AsNoTracking().Select(m => m.Id).ToListAsync(Ct), id => Assert.NotEqual(Guid.Empty, id));
        }
        finally
        {
            if (server is not null)
                await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }
}
