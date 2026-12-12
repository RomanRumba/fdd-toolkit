using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>`fdd migrate`: upgrades the database to the toolkit's current schema.</summary>
internal static class MigrateCommand
{
    public const string Help =
        """
        fdd migrate [options]

          Applies any pending schema migrations to the project's database.
          The fdd server also does this when it starts.
          A SQLite file is first copied to the backups folder next to it (the last 5 such copies are kept).

          --db <database>     The SQLite file, or a connection string. Default: the one in .mcp.json.
          --db-provider <p>   sqlite (default), sqlserver or postgres. Default: the one in .mcp.json.
          --dir <path>        The project folder. Default: the current folder.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        var mcp = new McpJsonFile(directory);
        if (args["db"] is null && mcp.ReadFddArgument("--db") is null)
        {
            await env.Error.WriteLineAsync("fdd migrate: no database. Run fdd init first, or pass --db.");
            return 1;
        }
        var (database, problem) = args["db"] is not null
            ? FddDatabase.Parse(args["db-provider"], args["db"])
            : FddDatabase.Parse(mcp.ReadFddArgument("--db-provider"), mcp.ReadFddArgument("--db"));
        if (database is null)
        {
            await env.Error.WriteLineAsync($"fdd migrate: {problem}");
            return 1;
        }
        if (!FddDatabase.Exists(database))
        {
            await env.Error.WriteLineAsync($"fdd migrate: {database} does not exist. Run fdd init to create it.");
            return 1;
        }

        await using var services = CliServices.For(database);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();

        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        if (pending.Count == 0)
        {
            await env.Out.WriteLineAsync($"{FddDatabase.Describe(database)} is up to date.");
            return 0;
        }

        if ((await db.Database.GetAppliedMigrationsAsync(ct)).Any()
            && await FddBackup.BeforeMigrationAsync(database, DateTime.UtcNow, ct) is { } backup)
            await env.Out.WriteLineAsync($"Copied the database to {backup} first.");

        await db.Database.MigrateAsync(ct);
        await env.Out.WriteLineAsync($"Applied {pending.Count} migration(s) to {FddDatabase.Describe(database)}:");
        foreach (var migration in pending)
            await env.Out.WriteLineAsync($"  {migration}");
        return 0;
    }
}
