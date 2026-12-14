using Fdd.Core.Persistence;
using Fdd.Core.Persistence.Versions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>`fdd restore --from &lt;backup&gt;`: puts a copy of a SQLite database back, after a copy of the current one.</summary>
internal static class RestoreCommand
{
    public const string Help =
        """
        fdd restore --from <backup> [options]

          Puts a copy of the project's SQLite database back, for example the copy that an upgrade made
          (backups\fdd-<time>-before-migration.db). Changes made after that copy are lost.
          The current database is copied first, so the restore can be undone.
          Close the Claude Code sessions of this project first.
          A SQL Server or PostgreSQL database is restored with the server's own tools.

          --from <file>       The copy to put back.
          --yes               Do it. Without it, the command only shows what it would do.
          --db <database>     The SQLite file. Default: the one in .mcp.json.
          --dir <path>        The project folder. Default: the current folder.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        if (args["from"] is not { Length: > 0 } from)
            return await Fail(env, "Pass --from <backup file>.");
        var source = Path.GetFullPath(Path.Combine(directory, from));
        if (!File.Exists(source))
            return await Fail(env, $"{source} does not exist.");
        var mcp = new McpJsonFile(directory);
        var (database, problem) = args["db"] is not null
            ? FddDatabase.Parse("sqlite", args["db"])
            : FddDatabase.Parse(mcp.ReadFddArgument("--db-provider"), mcp.ReadFddArgument("--db"));
        if (database is null)
            return await Fail(env, problem ?? "No database. Pass --db, or run the command in a project folder.");
        if (!database.IsSqlite)
            return await Fail(env, FddBackup.ServerAdvice(database));

        // A copy made by a newer toolkit cannot be opened by this one.
        var (copy, _) = FddDatabase.Parse("sqlite", source);
        await using (var services = CliServices.For(copy!))
        await using (var scope = services.CreateAsyncScope())
        {
            if (await FddSchema.CheckAsync(scope.ServiceProvider.GetRequiredService<FddDbContext>(), ct) is { } schemaProblem)
                return await Fail(env, $"{source}: {schemaProblem}");
        }
        SqliteConnection.ClearAllPools();

        if (!args.Has("yes"))
        {
            await env.Out.WriteLineAsync(
                $"""
                This puts {source} back as {database.Database}.
                Changes made after that copy are lost. The current database is copied first.
                Close the Claude Code sessions of this project, then run the command again with --yes. Nothing was changed.
                """);
            return 1;
        }
        if (File.Exists(database.Database) && InUse(database.Database))
            return await Fail(env, "The database is in use. Close the Claude Code sessions of this project, then try again. Nothing was changed.");

        if (File.Exists(database.Database))
        {
            var before = FddBackup.DefaultPath(database, DateTime.UtcNow);
            await FddBackup.BackupSqliteAsync(database, before, ct);
            SqliteConnection.ClearAllPools();
            await env.Out.WriteLineAsync($"Copied the current database to {before}.");
        }
        File.Copy(source, database.Database, overwrite: true);
        foreach (var extra in new[] { "-wal", "-shm" })
            if (File.Exists(database.Database + extra))
                File.Delete(database.Database + extra);
        await env.Out.WriteLineAsync($"Restored {database.Database} from {source}.");
        await env.Out.WriteLineAsync("If the copy is older than the installed toolkit, the server upgrades it at the next start (after a copy).");
        return 0;
    }

    /// <summary>
    /// True when another process has the SQLite file open (a running fdd server). Windows only: other systems do not
    /// lock files, so there the user must close the sessions.
    /// </summary>
    public static bool InUse(string file)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(file))
            return false;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static async Task<int> Fail(CliEnvironment env, string problem)
    {
        await env.Error.WriteLineAsync($"fdd restore: {problem}");
        return 1;
    }
}
