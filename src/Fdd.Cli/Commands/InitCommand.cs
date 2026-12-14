using System.Security.Cryptography;
using System.Text;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.Projects.Commands.InitializeProject;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd init`: creates the database (outside the repo), the project, you and your roles, the settings from a
/// preset, the docs folders, and registers the fdd MCP server in the project's .mcp.json.
/// </summary>
internal static class InitCommand
{
    /// <summary>The server's command when installed as a dotnet tool.</summary>
    public const string ServerCommand = "fdd-mcp";

    public const string Help =
        """
        fdd init [options]

          Sets up the FDD Toolkit for the project in the current folder.

          --project-name <name>  Project name. Default: the folder name.
          --name <name>          Your name. Default: git config user.name.
          --email <email>        Your email. Default: git config user.email.
          --preset <preset>      solo, small-team or company. Default: solo.
          --roles <a,b,...>      Your roles. Default: every role for solo, else project-owner,developer.
          --db <database>        The SQLite file. Default: %LOCALAPPDATA%\fdd\<folder>-<hash>\fdd.db
                                 Or a connection string without a password, with --db-provider.
          --db-provider <p>      sqlite (default), sqlserver or postgres.
          --dir <path>           The project folder. Default: the current folder.
          --server <path>        The fdd-mcp executable. Default: the installed fdd-mcp tool on the PATH,
                                 else the one next to fdd.
          --agent <name>         The agent to install skill files for. Default: claude.
          --force                Replace an existing fdd entry in .mcp.json.

          Skill files and setup documents that already exist are never overwritten.
        """;

    public static async Task<int> Run(CliArgs args, CliEnvironment env, CancellationToken ct)
    {
        var directory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        var folderName = new DirectoryInfo(directory).Name;
        var preset = (args["preset"] ?? Presets.Solo).Trim().ToLowerInvariant();
        var roles = args["roles"] is { } r
            ? r.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.ToLowerInvariant()).ToList()
            : preset == Presets.Solo
                ? BuiltInRoles.All.Select(x => x.Name).ToList()
                : [BuiltInRoles.ProjectOwner, BuiltInRoles.Developer];
        var name = args["name"] ?? env.GitConfig("user.name");
        var email = args["email"] ?? env.GitConfig("user.email");
        var (database, databaseProblem) = FddDatabase.Parse(args["db-provider"], args["db"] ?? DefaultDatabasePath(env.DataRoot, directory));
        // The installed tool is registered by name, so .mcp.json works whatever the machine's paths;
        // otherwise the full path of a development build.
        var installed = args["server"] is null ? env.FindOnPath(ServerCommand) : null;
        var server = installed ?? Path.GetFullPath(args["server"] ?? env.ServerExecutable);
        var serverCommand = installed is not null ? ServerCommand : server;

        if (!SkillsCommand.TryGetAgent(args, env, out var agent))
            return 1;

        var problems = new List<string>();
        if (database is null)
            problems.Add(databaseProblem!);
        if (!Directory.Exists(directory))
            problems.Add($"The folder {directory} does not exist.");
        if (string.IsNullOrWhiteSpace(name))
            problems.Add("Your name is unknown. Pass --name, or set git config user.name.");
        if (string.IsNullOrWhiteSpace(email))
            problems.Add("Your email is unknown. Pass --email, or set git config user.email.");
        if (installed is null && !File.Exists(server))
            problems.Add($"The fdd-mcp server was not found at {server}. Pass --server <path>.");
        // --db goes into .mcp.json, a file in the repo: a password must never be written there.
        if (database is not null && FddDatabase.HasPassword(database))
            problems.Add("The connection string holds a password, which would be written to .mcp.json. Use integrated " +
                "authentication (Windows, or a PostgreSQL .pgpass file), or run a team server and join it with fdd join.");
        var mcpJson = new McpJsonFile(directory);
        if (Directory.Exists(directory) && mcpJson.HasFddServer() && !args.Has("force"))
            problems.Add($"{McpJsonFile.FileName} already registers an fdd server. Pass --force to replace it.");
        if (problems.Count > 0)
            return Fail(env, problems);

        FddDatabase.PrepareLocation(database!);
        await using var services = CliServices.For(database!);
        if ((await CliServices.UpgradeAsync(services, database!, ct)).Problem is { } schemaProblem)
            return Fail(env, [schemaProblem]);

        Result<InitializedProject> created;
        await using (var scope = services.CreateAsyncScope())
        {
            created = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(
                new InitializeProjectCommand(args["project-name"] ?? folderName, name!, email!, roles, preset), ct);
        }
        if (!created.IsSuccess)
        {
            var hint = created.Error.Kind == ErrorKind.Conflict
                ? $" To start over, delete {database}, or pass --db with a new database."
                : "";
            return Fail(env, [created.Error.Message + hint]);
        }

        Directory.CreateDirectory(Path.Combine(directory, "docs", "features", "todo"));
        var keep = Path.Combine(directory, "docs", "features", "todo", ".gitkeep");
        if (!File.Exists(keep))
            await File.WriteAllTextAsync(keep, "", ct);
        var templates = await TemplateInstaller.Install(directory, agent, ct);

        // The provider is written only when it is not SQLite, so solo projects keep the short entry they always had.
        string[] databaseArgs = database!.IsSqlite
            ? ["--db", database.Database]
            : ["--db-provider", database.ProviderName, "--db", database.Database];
        mcpJson.WriteFddServer(serverCommand,
        [
            .. databaseArgs,
            "--project", created.Value.ProjectId.ToString(),
            "--person", created.Value.PersonId.ToString(),
        ]);
        // The installed tool starts from a copy of its version, so a later upgrade never finds it locked by a session.
        if (installed is not null)
        {
            var (runtime, _) = await ServerRuntimes.InstallAsync(env, ct);
            if (runtime is not null && runtime.Version == Core.Persistence.Versions.FddVersion.Current)
            {
                mcpJson.SetFddLaunch(ServerCommand, runtime.Entry);
                ServerRuntimes.Register(env, directory, runtime.Entry);
                serverCommand = $"{ServerCommand} {runtime.Version} (a copy in {Path.GetDirectoryName(runtime.Entry)})";
            }
        }

        await env.Out.WriteLineAsync(
            $"""
            FDD Toolkit is set up for {args["project-name"] ?? folderName}.

              Database   {database}
              Project    {created.Value.ProjectId}
              You        {name} <{email}>, roles: {string.Join(", ", roles)}
              Preset     {preset}
              Server     {serverCommand}, registered as "fdd" in {mcpJson.Path}
              Skills     {templates.Installed.Count(p => p.StartsWith(agent.SkillsDirectory, StringComparison.Ordinal))} installed in {agent.SkillsDirectory}, {templates.Kept.Count} existing file(s) kept
              Docs       setup documents in docs\ to fill in (project-description.md first)

            Restart Claude Code in this folder and approve the fdd server when asked.
            Then run: /setup-project (the architecture and coding rules come before the first feature).
            The database is outside the repo; back it up if the history matters to you.
            {McpJsonFile.FileName} holds paths and ids for this machine, so commit it only for solo projects.
            """);
        return 0;
    }

    /// <summary>One database per project folder, under the user's local app data, never inside the repo.</summary>
    internal static string DefaultDatabasePath(string dataRoot, string projectDirectory)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(projectDirectory.ToLowerInvariant())))[..8];
        var folder = new DirectoryInfo(projectDirectory).Name.ToLowerInvariant();
        return Path.Combine(dataRoot, $"{folder}-{hash}", "fdd.db");
    }

    private static int Fail(CliEnvironment env, IEnumerable<string> problems)
    {
        foreach (var problem in problems)
            env.Error.WriteLine($"fdd init: {problem}");
        return 1;
    }
}
