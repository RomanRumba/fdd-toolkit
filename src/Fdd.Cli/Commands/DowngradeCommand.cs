using Fdd.Core.Persistence;
using Fdd.Core.Persistence.Versions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd downgrade --to &lt;version&gt;`: brings the database back to an older toolkit version with the migrations' own
/// Down steps. Only the newer toolkit knows its migrations, so it runs before the older tools are installed.
/// </summary>
internal static class DowngradeCommand
{
    public const string Help =
        """
        fdd downgrade --to <version> [options]

          Brings the project's database back to an older toolkit version, so that version can open it.
          Run it with the newer toolkit (the one you use now), before you install the older one:
            1. Close the Claude Code sessions of this project.
            2. fdd downgrade --to 0.15.0            shows what it undoes and what data that deletes
            3. fdd downgrade --to 0.15.0 --yes      copies a SQLite file first, then undoes the migrations
            4. Install the older fdd and fdd-mcp tools (the command shows how), then fdd update
               (or fdd skills --update, for versions before 0.16.0).
          Data in tables and columns that the older version does not have is deleted. To go back to a
          copy instead, use fdd restore (changes made after the copy are lost).

          --to <version>      The older version, for example 0.15.0.
          --yes               Do it. Without it, the command only shows what it would do.
          --db <database>     The database. Default: the one in .mcp.json.
          --db-provider <p>   sqlite (default), sqlserver or postgres. Default: the one in .mcp.json.
          --dir <path>        The project folder. Default: the current folder.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        if (args["to"] is not { Length: > 0 } to)
            return await Fail(env, "Pass --to <version>, for example --to 0.15.0.");
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        var mcp = new McpJsonFile(directory);
        var (database, problem) = args["db"] is not null
            ? FddDatabase.Parse(args["db-provider"], args["db"])
            : FddDatabase.Parse(mcp.ReadFddArgument("--db-provider"), mcp.ReadFddArgument("--db"));
        if (database is null)
            return await Fail(env, problem ?? "No database. Pass --db, or run the command in a project folder.");
        if (!FddDatabase.Exists(database))
            return await Fail(env, $"{database} does not exist.");

        await using var services = CliServices.For(database);
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        if (await FddSchema.CheckAsync(db, ct) is { } schemaProblem)
            return await Fail(env, schemaProblem);

        var target = await FddSchema.LastMigrationOfAsync(db, to, ct);
        if (target is null)
            return await Fail(env,
                $"This database has no record of version {to}, and it is not a known release ({string.Join(", ", FddVersion.Releases.Keys)}). Nothing was changed.");
        var applied = await db.Database.GetAppliedMigrationsAsync(ct);
        if (!applied.Contains(target))
            return await Fail(env, $"The database is older than {to}. Install {to}, then run fdd update. Nothing was changed.");

        var undo = await FddSchema.MigrationsAfterAsync(db, target, ct);
        if (undo.Count == 0)
        {
            await env.Out.WriteLineAsync($"{FddDatabase.Describe(database)} already fits {to}.");
            await NextSteps(env, mcp, directory, to);
            return 0;
        }

        await env.Out.WriteLineAsync($"To bring {FddDatabase.Describe(database)} back to {to}, these migrations are undone (newest first):");
        foreach (var migration in undo)
            await env.Out.WriteLineAsync($"  {migration}");
        var losses = await FddSchema.DataLossAsync(db, undo, ct);
        if (losses.Count == 0)
            await env.Out.WriteLineAsync("No data is deleted: the tables and columns that are removed are empty.");
        else
        {
            await env.Out.WriteLineAsync("This data is deleted:");
            foreach (var loss in losses)
                await env.Out.WriteLineAsync($"  {loss.What}: {loss.Rows} row(s) with data ({loss.Migration})");
        }

        if (!args.Has("yes"))
        {
            await env.Out.WriteLineAsync(database.IsSqlite
                ? "A copy of the database is made first. Close the Claude Code sessions of this project, then run the command again with --yes. Nothing was changed."
                : $"{FddBackup.ServerAdvice(database)} Back up the database first, then run the command again with --yes. Nothing was changed.");
            return 1;
        }

        if (database.IsSqlite)
        {
            if (RestoreCommand.InUse(database.Database))
                return await Fail(env, "The database is in use. Close the Claude Code sessions of this project, then try again. Nothing was changed.");
            var backup = FddBackup.DefaultPath(database, DateTime.UtcNow, beforeMigration: true);
            await FddBackup.BackupSqliteAsync(database, backup, ct);
            await env.Out.WriteLineAsync($"Copied the database to {backup}.");
        }

        await FddSchema.DowngradeAsync(db, target, ct);
        await env.Out.WriteLineAsync($"Undid {undo.Count} migration(s). The database now fits {to}.");
        await NextSteps(env, mcp, directory, to);
        return 0;
    }

    /// <summary>
    /// Points .mcp.json back at the installed fdd-mcp tool, so no copy of the newer server upgrades the database again,
    /// and shows how to install the older tools.
    /// </summary>
    private static async Task NextSteps(CliEnvironment env, McpJsonFile mcp, string directory, string to)
    {
        if (mcp.ReadRuntimeEntry() is not null)
        {
            mcp.SetFddLaunch(InitCommand.ServerCommand, runtimeEntry: null);
            ServerRuntimes.Register(env, directory, entry: null);
            SkillsCommand.WriteAgentConfigs(directory, await TemplateInstaller.ReadAgents(directory, CancellationToken.None));
            await env.Out.WriteLineAsync(".mcp.json now starts the installed fdd-mcp tool. Do not start a session before the older tools are installed.");
        }
        var hasUpdate = Version.TryParse(FddVersion.Release(to), out var version) && version >= new Version(0, 16, 0);
        await env.Out.WriteLineAsync(
            $"""
            Next, install {to}:
              dotnet tool update -g Fdd.Toolkit --version {to} --allow-downgrade
              dotnet tool update -g Fdd.Toolkit.Server --version {to} --allow-downgrade
              {(hasUpdate ? "fdd update" : "fdd skills --update")}
            """);
    }

    private static async Task<int> Fail(CliEnvironment env, string problem)
    {
        await env.Error.WriteLineAsync($"fdd downgrade: {problem}");
        return 1;
    }
}
