using Fdd.Core.Persistence;
using Fdd.Core.Persistence.Versions;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd update`: brings the project in this folder to the installed toolkit version, up or down: the database
/// schema, the server copy that .mcp.json starts, and the skills.
/// </summary>
internal static class UpdateCommand
{
    public const string Help =
        """
        fdd update [options]

          Brings the project in this folder to the installed toolkit version. Run it after you install
          a new version of the fdd and fdd-mcp tools (or an older one, after fdd downgrade).

          1. Checks that fdd and fdd-mcp are the same version.
          2. Copies fdd-mcp to a folder of its version, and points .mcp.json at that copy. Open
             sessions keep their server, so the tools can be installed again while sessions run.
          3. Upgrades the database (a SQLite file is copied first) and records the version.
          4. Updates the skills and setup documents (fdd skills --update).
          5. Deletes old server copies that no project uses, and names the ones open sessions still use.

          In team mode (fdd join) only the skills and the version header in .mcp.json change; the
          team server is upgraded on the server.

          --no-skills     Do not update the skills.
          --dir <path>    The project folder. Default: the current folder.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        var mcp = new McpJsonFile(directory);
        if (!mcp.HasFddServer())
            return await Fail(env, $"{mcp.Path} registers no fdd server. Run fdd init (solo) or fdd join (team) first.");

        await env.Out.WriteLineAsync($"FDD Toolkit {FddVersion.Current}");

        if (mcp.ReadFddUrl() is { } url)
        {
            mcp.SetFddHeader(McpJsonFile.VersionHeader, FddVersion.Current);
            await SyncAgentConfigs(env, directory, ct);
            await env.Out.WriteLineAsync($"Team server {url}: .mcp.json now tells it that this project uses {FddVersion.Current}.");
            await env.Out.WriteLineAsync($"The server must run {FddVersion.MajorMinor(FddVersion.Current)}.x. Ask your admin if it refuses the connection.");
            return await Skills(args, env, directory, ct);
        }

        // 1 and 2: the server copy. First, so a server of another version never gets a database it does not know.
        var oldEntry = mcp.ReadRuntimeEntry();
        var command = mcp.ReadFddCommand();
        var usesTool = oldEntry is not null || command == InitCommand.ServerCommand;
        string? newEntry = null;
        if (usesTool)
        {
            var (runtime, problem) = await ServerRuntimes.InstallAsync(env, ct);
            if (runtime is null)
                return await Fail(env, problem!);
            if (runtime.Version != FddVersion.Current)
                return await Fail(env,
                    $"fdd is {FddVersion.Current} but fdd-mcp is {runtime.Version}. Install both tools at the same version, then run fdd update again. Nothing was changed.");
            newEntry = runtime.Entry;
        }
        else
        {
            await env.Out.WriteLineAsync($"Server: .mcp.json starts {command}, not the installed tool, so it is not changed.");
        }

        // 3: the database.
        var (database, dbProblem) = FddDatabase.Parse(mcp.ReadFddArgument("--db-provider"), mcp.ReadFddArgument("--db"));
        if (database is null)
            return await Fail(env, dbProblem!);
        if (!FddDatabase.Exists(database))
            return await Fail(env, $"{database} does not exist. Run fdd init to create it.");
        await using (var services = CliServices.For(database))
        {
            var (result, schemaProblem) = await CliServices.UpgradeAsync(services, database, ct);
            if (result is null)
                return await Fail(env, schemaProblem!);
            if (result.Backup is not null)
                await env.Out.WriteLineAsync($"Database: copied to {result.Backup} first.");
            await env.Out.WriteLineAsync(result.Applied.Count == 0
                ? $"Database: {FddDatabase.Describe(database)} is up to date."
                : $"Database: applied {result.Applied.Count} migration(s): {string.Join(", ", result.Applied)}.");
        }

        if (newEntry is not null)
        {
            mcp.SetFddLaunch(InitCommand.ServerCommand, newEntry);
            ServerRuntimes.Register(env, directory, newEntry);
            await env.Out.WriteLineAsync($"Server: .mcp.json starts {newEntry}.");
            await SyncAgentConfigs(env, directory, ct);
        }

        var skills = await Skills(args, env, directory, ct);

        if (newEntry is not null)
        {
            var oldVersion = oldEntry is null ? null : Path.GetFileName(Path.GetDirectoryName(oldEntry));
            foreach (var old in ServerRuntimes.CleanUp(env, newEntry))
            {
                if (old.Deleted)
                    await env.Out.WriteLineAsync($"Deleted the unused server copy {old.Version}.");
                else if (old.InUse)
                    await env.Out.WriteLineAsync($"Server copy {old.Version} is still in use by open sessions. Start them again to use {FddVersion.Current}; the next fdd update deletes it.");
                else if (old.Version == oldVersion)
                    await env.Out.WriteLineAsync($"Server copy {old.Version} is kept for: {string.Join(", ", old.UsedBy)}. Run fdd update there too.");
            }
            await env.Out.WriteLineAsync("Start a new AI agent session in this folder to use the new version.");
        }
        return skills;
    }

    /// <summary>The other agents' MCP files follow .mcp.json, also with --no-skills.</summary>
    private static async Task SyncAgentConfigs(CliEnvironment env, string directory, CancellationToken ct)
    {
        var files = SkillsCommand.WriteAgentConfigs(directory, await TemplateInstaller.ReadAgents(directory, ct));
        if (files.Count > 0)
            await env.Out.WriteLineAsync($"Server: also written to {string.Join(", ", files)}.");
    }

    private static async Task<int> Skills(CliArgs args, CliEnvironment env, string directory, CancellationToken ct)
    {
        if (args.Has("no-skills"))
            return 0;
        return await SkillsCommand.Run(CliArgs.Parse(["skills", "--update", "--dir", directory]), env, ct);
    }

    private static async Task<int> Fail(CliEnvironment env, string problem)
    {
        await env.Error.WriteLineAsync($"fdd update: {problem}");
        return 1;
    }
}
