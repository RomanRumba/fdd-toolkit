using Fdd.Cli;
using Fdd.Cli.Commands;

// The first Ctrl+C lets agent work end neatly (its job is released); the second one ends the process at once.
using var stop = new CancellationTokenSource();
if (args is ["agent", ..])
{
    Console.CancelKeyPress += (_, e) =>
    {
        if (stop.IsCancellationRequested)
            return;
        e.Cancel = true;
        stop.Cancel();
    };
}
return await Cli.Run(args, CliEnvironment.Real(), stop.Token);

namespace Fdd.Cli
{
    internal static class Cli
    {
        private const string Usage =
            """
            fdd: setup, migrations and connections for the FDD Toolkit.
            Everything else happens through the fdd MCP server, from your AI agent.

            Commands:
              init        Set up the toolkit for the project in this folder.
              update      Bring this project to the installed toolkit version (database, server, skills).
              adopt       Move FDD from a folder of its own (init --code) into the codebase.
              downgrade   Bring the database back to an older toolkit version (run it with the newer one).
              migrate     Upgrade the project's database to the current schema.
              backup      Copy the project's SQLite database (safe while the server runs).
              restore     Put a copy of the project's SQLite database back.
              skills      Install skill files and setup documents this project is missing.
              connection  Add, list or update connections to external systems (secrets stay out of the AI).
              key         Create an encryption key for connection credentials.
              agent       Add AI agents and let them finish approved features (agent hand-off), build a vision (agent loop) or work the queue (agent run).

            Team mode:
              join        Connect the project in this folder to a team server.
              server      Set up a project on a team server (run on the server).
              token       Create, list or revoke personal access tokens (run on the server).

            Run fdd <command> --help for its options.
            """;

        /// <summary>The toolkit's version, from the package version set in Directory.Build.props.</summary>
        public static string Version => Fdd.Core.Persistence.Versions.FddVersion.Current;

        public static async Task<int> Run(string[] rawArgs, CliEnvironment env, CancellationToken ct)
        {
            var args = CliArgs.Parse(rawArgs);
            if (args.Problems.Count > 0)
            {
                foreach (var problem in args.Problems)
                    await env.Error.WriteLineAsync($"fdd: {problem}");
                return 2;
            }

            switch (args.Command)
            {
                case null when args.Has("version"):
                    await env.Out.WriteLineAsync(Version);
                    return 0;
                case "init" when args.Has("help"):
                    await env.Out.WriteLineAsync(InitCommand.Help);
                    return 0;
                case "init":
                    return await InitCommand.Run(args, env, ct);
                case "update" when args.Has("help"):
                    await env.Out.WriteLineAsync(UpdateCommand.Help);
                    return 0;
                case "update":
                    return await UpdateCommand.Run(args, env, ct);
                case "adopt" when args.Has("help"):
                    await env.Out.WriteLineAsync(AdoptCommand.Help);
                    return 0;
                case "adopt":
                    return await AdoptCommand.Run(args, env, ct);
                case "downgrade" when args.Has("help"):
                    await env.Out.WriteLineAsync(DowngradeCommand.Help);
                    return 0;
                case "downgrade":
                    return await DowngradeCommand.Run(args, env, ct);
                case "restore" when args.Has("help"):
                    await env.Out.WriteLineAsync(RestoreCommand.Help);
                    return 0;
                case "restore":
                    return await RestoreCommand.Run(args, env, ct);
                case "migrate" when args.Has("help"):
                    await env.Out.WriteLineAsync(MigrateCommand.Help);
                    return 0;
                case "migrate":
                    return await MigrateCommand.Run(args, env, ct);
                case "backup" when args.Has("help"):
                    await env.Out.WriteLineAsync(BackupCommand.Help);
                    return 0;
                case "backup":
                    return await BackupCommand.Run(args, env, ct);
                case "skills" when args.Has("help"):
                    await env.Out.WriteLineAsync(SkillsCommand.Help);
                    return 0;
                case "skills":
                    return await SkillsCommand.Run(args, env, ct);
                case "connection" when args.Has("help") || args.Action is null:
                    await env.Out.WriteLineAsync(ConnectionCommand.Help);
                    return args.Has("help") ? 0 : 2;
                case "connection":
                    return await ConnectionCommand.Run(args, args.Action, env, ct);
                case "key" when args.Has("help"):
                    await env.Out.WriteLineAsync(KeyCommand.Help);
                    return 0;
                case "key":
                    return await KeyCommand.Run(env);
                case "agent" when args.Has("help") || args.Action is null:
                    await env.Out.WriteLineAsync(AgentCommand.Help);
                    return args.Has("help") ? 0 : 2;
                case "agent":
                    try
                    {
                        return await AgentCommand.Run(args, args.Action, env, ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        await env.Error.WriteLineAsync($"fdd agent {args.Action}: stopped by you.");
                        return 130;
                    }
                case "join" when args.Has("help"):
                    await env.Out.WriteLineAsync(JoinCommand.Help);
                    return 0;
                case "join":
                    return await JoinCommand.Run(args, env, ct);
                case "server" when args.Has("help") || args.Action is null:
                    await env.Out.WriteLineAsync(ServerCommand.Help);
                    return args.Has("help") ? 0 : 2;
                case "server":
                    return await ServerCommand.Run(args, args.Action, env, ct);
                case "token" when args.Has("help") || args.Action is null:
                    await env.Out.WriteLineAsync(TokenCommand.Help);
                    return args.Has("help") ? 0 : 2;
                case "token":
                    return await TokenCommand.Run(args, args.Action, env, ct);
                case null or "help":
                    await env.Out.WriteLineAsync(Usage);
                    return args.Command is null && !args.Has("help") ? 2 : 0;
                default:
                    await env.Error.WriteLineAsync($"fdd: unknown command \"{args.Command}\".");
                    await env.Error.WriteLineAsync(Usage);
                    return 2;
            }
        }
    }
}
