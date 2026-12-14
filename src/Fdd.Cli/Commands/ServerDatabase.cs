using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>
/// The team server's database, for admin commands run on the server: `--db` (or FDD_DB) with `--db-provider` (or
/// FDD_DB_PROVIDER), and `--project` (an id or a name) when the database holds more than one project.
/// </summary>
internal static class ServerDatabase
{
    public const string Options =
        """
          --db <database>      The server's database: a SQLite file, or a connection string. Default: FDD_DB.
          --db-provider <p>    sqlite (default), sqlserver or postgres. Default: FDD_DB_PROVIDER.
        """;

    /// <summary>The database the user named, or a message saying what is wrong.</summary>
    public static (DatabaseSettings? Database, string? Problem) From(CliArgs args, CliEnvironment env) =>
        FddDatabase.Parse(args["db-provider"] ?? env.GetVariable("FDD_DB_PROVIDER"), args["db"] ?? env.GetVariable("FDD_DB"));

    /// <summary>The project the command is about, or a message saying why it is unclear.</summary>
    public static async Task<(Guid? Id, string? Problem)> ProjectAsync(ServiceProvider services, string? wanted, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        if (await Fdd.Core.Persistence.Versions.FddSchema.CheckAsync(db, ct) is { } schemaProblem)
            return (null, schemaProblem);
        var projects = await db.Projects.AsNoTracking().Select(p => new { p.Id, p.Name }).ToListAsync(ct);

        if (wanted is not null)
        {
            var match = projects.FirstOrDefault(p => p.Id.ToString() == wanted.Trim() || string.Equals(p.Name, wanted.Trim(), StringComparison.OrdinalIgnoreCase));
            return match is null ? (null, $"No project \"{wanted}\" in this database.") : (match.Id, null);
        }
        return projects.Count switch
        {
            0 => (null, "This database has no project yet. Run fdd server init first."),
            1 => (projects[0].Id, null),
            _ => (null, "This database holds several projects; pass --project <name or id>: " + string.Join(", ", projects.Select(p => p.Name))),
        };
    }

    public static async Task<Guid?> PersonAsync(ServiceProvider services, string email, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        return await db.People.AsNoTracking().Where(p => p.Email == email.Trim()).Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct);
    }
}
