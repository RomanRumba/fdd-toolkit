using Fdd.Core.Persistence;

namespace Fdd.Cli.Commands;

/// <summary>`fdd backup`: copies the project's SQLite database, safely even while the fdd server runs.</summary>
internal static class BackupCommand
{
    public const string Help =
        """
        fdd backup [options]

          Copies the project's SQLite database. It is safe while the fdd server runs.
          Default target: a backups folder next to the database, e.g. backups\fdd-20261201-143005.db.
          To restore, stop your AI agent, copy the backup over the database file, and delete any -wal and -shm files next to it.
          A SQL Server or PostgreSQL database is backed up with the server's own tools.

          --out <file>        Where to write the copy. It must not exist.
          --db <database>     The SQLite file. Default: the one in .mcp.json.
          --db-provider <p>   sqlite (default), sqlserver or postgres. Default: the one in .mcp.json.
          --dir <path>        The project folder. Default: the current folder.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        var mcp = new McpJsonFile(directory);
        if (args["db"] is null && mcp.ReadFddArgument("--db") is null)
        {
            await env.Error.WriteLineAsync("fdd backup: no database. Run fdd init first, or pass --db.");
            return 1;
        }
        var (database, problem) = args["db"] is not null
            ? FddDatabase.Parse(args["db-provider"], args["db"])
            : FddDatabase.Parse(mcp.ReadFddArgument("--db-provider"), mcp.ReadFddArgument("--db"));
        if (database is null)
        {
            await env.Error.WriteLineAsync($"fdd backup: {problem}");
            return 1;
        }
        if (!database.IsSqlite)
        {
            await env.Error.WriteLineAsync($"fdd backup: {FddBackup.ServerAdvice(database)}");
            return 1;
        }
        if (!FddDatabase.Exists(database))
        {
            await env.Error.WriteLineAsync($"fdd backup: {database} does not exist.");
            return 1;
        }

        var target = args["out"] is { } outPath
            ? Path.GetFullPath(Path.Combine(directory, outPath))
            : FddBackup.DefaultPath(database, DateTime.UtcNow);
        try
        {
            await FddBackup.BackupSqliteAsync(database, target, ct);
        }
        catch (IOException e)
        {
            await env.Error.WriteLineAsync($"fdd backup: {e.Message}");
            return 1;
        }

        await env.Out.WriteLineAsync($"Copied {database} to {target}.");
        await env.Out.WriteLineAsync("To restore it, stop your AI agent, copy the backup over the database file, and delete any -wal and -shm files next to it.");
        return 0;
    }
}
