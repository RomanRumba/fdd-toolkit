using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.HandOff.Commands.GiveToAgents;
using Fdd.Core.Features.HandOff.Queries.GetHandOff;
using Fdd.Core.Features.People.Commands.AddPerson;
using Fdd.Core.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd agent`: AI agents that work the FDD queue on their own. `add` and `list` act as the project's local person from
/// .mcp.json (local mode); `run` claims jobs as the agent and starts one agent session for each job, in a git worktree
/// on its own branch, against the local database or a team server.
/// </summary>
internal static class AgentCommand
{
    public const string Help =
        """
        fdd agent add  --name <name> [--email <email>] [--roles developer,senior-developer]
        fdd agent list
        fdd agent ready
        fdd agent run  [--agent <name, email or id>] [--jobs 1] [--parallel 1] [--timeout 60]
                       [--base <branch>] [--with <ai agent>] [--command "<command line>"]
        fdd agent run  --url <team server> [--token-file <file>] [same options, without --agent]
        fdd agent loop [--verify "<build and test command>"] [--style "<style command>"] [--agents <a,b>]
                       [--max-sessions 50] [--hours 8] [--timeout 60] [--verify-timeout 15]
                       [--base <branch>] [--with ...] [--command ...]
        fdd agent hand-off [<feature>] [--once] [--poll 60] [--allow-missing-code]
                       [--max-sessions <n>] [--hours <n>] [the other options of loop]

          AI agents are people of kind agent. The project's agents.* settings, which only a
          human changes, say which steps they may do. Adding features (agents.add-feature) and confirming
          completion (agents.complete-feature) are off by default.

          add       Adds an agent to the project (local mode). Default email: <name>@agents.local;
                    default role: developer. On a team server, add agents with add_person (agent: true)
                    and make each a token with fdd token create on the server.
          list      Lists the project's agents (local mode).
          ready     Checks that the setup is ready for agents that work alone: the setup documents in docs/
                    (project description, coding rules, database overview, hosting stack, restrictions and
                    security, domain model, decision records) are filled in, not the template, and committed.
                    Exit code 0 when ready, 1 with the list of what is missing. fdd agent loop checks it too.
          run       Takes up to --jobs jobs from the queue for one agent, --parallel at a time. For each job it
                    claims the job as the agent, makes a git worktree on the branch fdd/<ref> next to the
                    repository (<repository>.agents/), and starts an agent session there with the agent's own
                    MCP config. A session that runs longer than --timeout minutes is stopped and its job released.
                    The worktree is removed when the session left no uncommitted changes; a branch with
                    commits stays for a human to review and merge. Logs: <repository>.agents/logs/.

          Team mode The runner works against a team server when --url is given or .mcp.json holds the server
                    (fdd join). It signs in with the agent's own token, from FDD_AGENT_TOKEN or --token-file,
                    never from the command line, and the sessions get it the same way: no file holds it.
                    The machine needs no database, only the server's url and a clone of the repository, so
                    agents can run on any machine that reaches the server.

          loop      Works towards the approved vision (/vision) until it is achieved: an agent checks the criteria and
                    adds the missing features, the agents design, build, review and complete them one by one, and
                    then the criteria are checked again. The code goes to the branch fdd/vis-<id>, made from the
                    main branch, and each feature has its own branch from it. A feature joins it only when it merges
                    and the checks pass on the result; else it goes back to build. When the vision is achieved, its
                    branch is merged into the main branch, after the checks passed on that result too.
                    It stops when the vision is achieved (exit code 0), or (exit code 1) at a limit, when something
                    waits for a human, or when a round adds nothing. Run it again to go on.
                    It does not start when fdd agent ready finds gaps, or when the checks fail on the vision's
                    branch before any agent works.
                    Use agents with the roles developer,senior-developer. A panel of three fresh sessions
                    (security, hosting, coding) decides each review gate.
                    Default: all the project's agents. On a team server, give one token for each, with commas.
                    --verify     Builds and tests the project. Default: the project setting checks.test.
                    --style      Checks the coding style, as in docs/coding-rules.md. Default: checks.style.
                    --no-verify  Run neither; trust the agents. Not recommended.
                    --base       The main branch. Default: the branch that the shared branch was made from, else the
                                 setting git.main-branch, else the branch that is checked out.
                    With claude, the first word of each check (such as dotnet) is added to the tools it may run.
                    The setting git.feature-branches: false means that you merge finished work yourself.
                    Nothing is pushed. A main branch that is open with changes that are not committed is not touched.
          hand-off  Takes the approved features (/new-feature, /approve-feature) and finishes each one: the agents
                    analyze, design, build, review and complete it, from the stage where it is now. With <feature>
                    (such as FDD-1a2b3c4d), only that one, then it stops. Else it goes on until you press Ctrl+C:
                    when no feature is ready, it looks again every --poll seconds, which uses no tokens. --once stops
                    then. A feature waits for the ones it builds on, and for their code to be in this repository
                    (--allow-missing-code starts it without). One that needs a human is left, and the next one starts.
                    A build that a human started stays theirs until they give it to agents (/hand-off <feature>, or name
                    it here). Commit half-done work on the branch fdd/<ref>: the agents go on from there.
                    Each feature has its own branch, made from fdd/hand-off, which holds the finished features that you
                    did not approve yet, and follows the main branch. A finished feature is merged into the main branch
                    when the checks pass on the result: at once with agents.complete-feature, else after you approve it
                    (/hand-off approve <feature>), in the order in which they were built.
                    When the AI service has a limit, or sessions of different features fail, it waits and tries again.
                    There is no limit of sessions or hours unless you give one. It checks the setup and the tests
                    first, as loop does, and never takes a feature of a vision. One loop or hand-off runs in a
                    repository at a time: when a hand-off runs already, naming a feature puts it next in that one.
                    A report of each feature: <repository>.agents/hand-off-report.md.
          --with    The AI agent CLI that does the jobs: claude (default), codex, gemini, copilot, cursor or
                    opencode. It must be on the PATH. Each gets the fdd server in its own way, acting as the
                    agent, and the token only in its environment. FDD_AGENT_WITH sets it too. Only
                    claude has done real headless runs (two small projects on Windows); the other profiles
                    follow the agents' documentation and are not yet tried.
          --command The session's command line, to change the agent's default: {prompt}, {workItemId}, {job},
                    {ref}, {mcpConfig} (the agent's config file) and {mcpOptions} (codex) are filled in.
                    Default for claude:
                    claude -p "{prompt}" --mcp-config "{mcpConfig}" --strict-mcp-config
                      --permission-mode acceptEdits --allowedTools "mcp__fdd" "Bash(git:*)" "PowerShell(git *)"
                    Add the build and test commands your project needs to the agent's allowed tools.
                    FDD_AGENT_COMMAND sets it too.
          --dir     The project folder. Default: the current folder.

          The agent panel reviews the code an agent built, in three fresh sessions: one agent can do both.
        """;

    public static async Task<int> Run(CliArgs args, string? action, CliEnvironment env, CancellationToken ct)
    {
        var projectDirectory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        if (action == "ready")
            return await SetupReadiness.Report(env, projectDirectory, ct);

        // Team mode: the server from --url, or the http entry in .mcp.json. The agent signs in with its own token.
        var teamUrl = args["url"] ?? new McpJsonFile(projectDirectory).ReadFddUrl();
        if (teamUrl is not null)
        {
            if (action is not ("run" or "loop" or HandOffAction))
            {
                await env.Error.WriteLineAsync(
                    $"fdd agent {action}: on a team server, add agents with add_person (agent: true), and make each a token with fdd token create on the server.");
                return action is "add" or "list" ? 1 : await Usage(env);
            }
            return await RunTeam(args, env, projectDirectory, teamUrl, loop: action is "loop" or HandOffAction, ct);
        }

        var (target, problem) = ConnectionCommand.Local(args, env);
        if (target is not var (database, projectId, personId))
        {
            await env.Error.WriteLineAsync($"fdd agent: {problem?.Replace("fdd connection", "fdd agent")}");
            return 1;
        }

        await using var services = CliServices.For(database, projectId, personId, env.ConfigureServices);
        if (await CliServices.SchemaProblemAsync(services, ct) is { } schemaProblem)
        {
            await env.Error.WriteLineAsync($"fdd agent: {schemaProblem}");
            return 1;
        }
        return action switch
        {
            "add" => await Add(args, env, services, ct),
            "list" => await List(env, services, ct),
            "run" => await RunLocal(args, env, services, projectDirectory, database, projectId, ct),
            "loop" or HandOffAction => await LoopLocal(args, env, services, projectDirectory, database, projectId, ct),
            _ => await Usage(env),
        };
    }

    private const string HandOffAction = "hand-off";

    private static async Task<int> Usage(CliEnvironment env)
    {
        await env.Error.WriteLineAsync(Help);
        return 2;
    }

    private static async Task<int> Add(CliArgs args, CliEnvironment env, ServiceProvider services, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(args["name"]))
        {
            await env.Error.WriteLineAsync("fdd agent add: --name is required.");
            return 2;
        }
        var name = args["name"]!.Trim();
        var email = args["email"] ?? $"{Slug(name)}@agents.local";
        var roles = (args["roles"] ?? BuiltInRoles.Developer).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        await using var scope = services.CreateAsyncScope();
        var added = await scope.ServiceProvider.GetRequiredService<IDispatcher>()
            .Send(new AddPersonCommand(name, email, roles, null, Agent: true), ct);
        if (!added.IsSuccess)
        {
            await env.Error.WriteLineAsync($"fdd agent add: {added.Error.Message}");
            return 1;
        }
        await env.Out.WriteLineAsync($"Added the agent {name} <{email}> ({string.Join(", ", roles)}), id {added.Value}.");
        await env.Out.WriteLineAsync($"Start it with: fdd agent run --agent \"{name}\"");
        return 0;
    }

    private static async Task<int> List(CliEnvironment env, ServiceProvider services, CancellationToken ct)
    {
        var agents = await LocalAgentQueue.Agents(services, ct);
        if (agents.Count == 0)
            await env.Out.WriteLineAsync("No agents in this project. Add one with fdd agent add --name <name>.");
        foreach (var agent in agents)
            await env.Out.WriteLineAsync($"{agent.Name} <{agent.Email}>  {string.Join(", ", agent.Roles)}  {agent.Id}");
        return 0;
    }

    private sealed record Limits(int Jobs, int Parallel, TimeSpan Timeout);

    private static async Task<Limits?> ReadLimits(CliArgs args, CliEnvironment env)
    {
        if (!TryInt(args["jobs"], 1, 1, 100, out var jobs) || !TryInt(args["parallel"], 1, 1, 8, out var parallel)
            || !TryInt(args["timeout"], 60, 1, 24 * 60, out var minutes))
        {
            await env.Error.WriteLineAsync("fdd agent run: --jobs is 1 to 100, --parallel 1 to 8, --timeout 1 to 1440 minutes.");
            return null;
        }
        return new Limits(jobs, parallel, TimeSpan.FromMinutes(minutes));
    }

    private static async Task<int> RunLocal(
        CliArgs args, CliEnvironment env, ServiceProvider services, string projectDirectory,
        DatabaseSettings database, Guid projectId, CancellationToken ct)
    {
        if (await ReadLimits(args, env) is not { } limits)
            return 2;

        // Which agent.
        var agents = await LocalAgentQueue.Agents(services, ct);
        var wanted = args["agent"];
        var matches = wanted is null ? agents : agents.Where(a =>
            string.Equals(a.Name, wanted, StringComparison.OrdinalIgnoreCase)
            || string.Equals(a.Email, wanted, StringComparison.OrdinalIgnoreCase)
            || a.Id.ToString() == wanted).ToList();
        if (matches.Count != 1)
        {
            await env.Error.WriteLineAsync(agents.Count == 0
                ? "fdd agent run: no agents in this project. Add one with fdd agent add --name <name>."
                : $"fdd agent run: name one agent with --agent. Agents: {string.Join(", ", agents.Select(a => a.Name))}.");
            return 2;
        }
        var agent = matches[0];

        if ((new McpJsonFile(projectDirectory).ReadFddSpec() as StdioMcpServer)?.ActingAs(agent.Id) is not { } server)
        {
            await env.Error.WriteLineAsync("fdd agent run: the fdd entry in .mcp.json has no --person. Run fdd init --force.");
            return 1;
        }
        var claimDuration = await LocalAgentQueue.ClaimDurationOf(services, projectId, ct);
        await using var queue = new LocalAgentQueue(
            CliServices.For(database, projectId, agent.Id, env.ConfigureServices), agent.Name, claimDuration, server);
        return await Work(args, env, queue, limits, projectDirectory, ct);
    }

    private static async Task<int> LoopLocal(
        CliArgs args, CliEnvironment env, ServiceProvider services, string projectDirectory,
        DatabaseSettings database, Guid projectId, CancellationToken ct)
    {
        var all = await LocalAgentQueue.Agents(services, ct);
        var names = args["agents"]?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var chosen = names is null ? all : names
            .SelectMany(n => all.Where(a => string.Equals(a.Name, n, StringComparison.OrdinalIgnoreCase)
                || string.Equals(a.Email, n, StringComparison.OrdinalIgnoreCase) || a.Id.ToString() == n)).Distinct().ToList();
        if (chosen.Count == 0 || (names is not null && chosen.Count != names.Length))
        {
            await env.Error.WriteLineAsync(all.Count == 0
                ? $"fdd agent {args.Action}: no agents in this project. Add two: fdd agent add --name <name> --roles developer,senior-developer."
                : $"fdd agent {args.Action}: --agents does not match. Agents: {string.Join(", ", all.Select(a => a.Name))}.");
            return 2;
        }

        var server = new McpJsonFile(projectDirectory).ReadFddSpec() as StdioMcpServer;
        var claimDuration = await LocalAgentQueue.ClaimDurationOf(services, projectId, ct);
        var queues = new List<IAgentQueue>();
        try
        {
            foreach (var agent in chosen)
            {
                if (server?.ActingAs(agent.Id) is not { } asAgent)
                {
                    await env.Error.WriteLineAsync($"fdd agent {args.Action}: the fdd entry in .mcp.json has no --person. Run fdd init --force.");
                    return 1;
                }
                queues.Add(new LocalAgentQueue(CliServices.For(database, projectId, agent.Id, env.ConfigureServices), agent.Name, claimDuration, asAgent));
            }
            return await Loop(args, env, queues, projectDirectory, Give, ct);
        }
        finally
        {
            foreach (var queue in queues)
                await queue.DisposeAsync();
        }

        // Naming a feature is the user's own decision to give it to agents.
        async Task<string?> Give(Guid feature, CancellationToken stop)
        {
            await using var scope = services.CreateAsyncScope();
            var given = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new GiveToAgentsCommand(feature), stop);
            return given.IsSuccess ? null : given.Error!.Message;
        }
    }

    private static async Task<int> RunTeam(
        CliArgs args, CliEnvironment env, string projectDirectory, string url, bool loop, CancellationToken ct)
    {
        if (JoinCommand.ServerUrl(url) is not { } server)
        {
            await env.Error.WriteLineAsync($"fdd agent run: \"{url}\" is not an http or https url.");
            return 2;
        }
        var limits = loop ? null : await ReadLimits(args, env);
        if (limits is null && !loop)
            return 2;

        // The agent's token: from a file (--token-file) or FDD_AGENT_TOKEN, never from the command line. A loop takes
        // one for each agent, separated by commas.
        var tokens = new List<string>();
        if (args["token-file"] is { } files)
        {
            foreach (var file in loop ? files.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [files])
            {
                var path = Path.GetFullPath(file, projectDirectory);
                if (!File.Exists(path))
                {
                    await env.Error.WriteLineAsync($"fdd agent {args.Action}: the token file {path} does not exist.");
                    return 1;
                }
                tokens.Add((await File.ReadAllTextAsync(path, ct)).Trim());
            }
        }
        else if (env.GetVariable(TeamAgentQueue.TokenVariable) is { } variable)
        {
            tokens.AddRange(loop ? variable.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [variable.Trim()]);
        }
        if (tokens.Count == 0 || tokens.Any(string.IsNullOrEmpty))
        {
            await env.Error.WriteLineAsync(
                $"fdd agent {args.Action}: team mode needs the agent's own token. Set {TeamAgentQueue.TokenVariable}, or give --token-file <file>. " +
                "The server admin makes it with fdd token create --email <agent's email>." + (loop ? " A loop takes one for each agent, separated by commas." : ""));
            return 1;
        }

        var queues = new List<IAgentQueue>();
        try
        {
            foreach (var token in tokens)
            {
                var (queue, problem) = await TeamAgentQueue.Connect(server, token, env, ct);
                if (queue is null)
                {
                    await env.Error.WriteLineAsync($"fdd agent {args.Action}: {problem}");
                    return 1;
                }
                queues.Add(queue);
                await env.Out.WriteLineAsync($"Team server {server}, signed in as the agent {queue.AgentName}.");
            }
            return limits is null
                ? await Loop(args, env, queues, projectDirectory, give: null, ct)
                : await Work(args, env, queues[0], limits, projectDirectory, ct);
        }
        finally
        {
            foreach (var queue in queues)
                await queue.DisposeAsync();
        }
    }

    private sealed record Workspace(SessionRunner Runner, IReadOnlyList<SessionSetup> Sessions, string BaseBranch);

    /// <summary>The AI agent, the repository, the base branch and each agent's own MCP config; or the exit code.</summary>
    private static async Task<(Workspace? Work, int Exit)> Prepare(
        CliArgs args, CliEnvironment env, IReadOnlyList<IAgentQueue> queues, TimeSpan timeout, string projectDirectory,
        CancellationToken ct, IEnumerable<string>? allowedTools = null)
    {
        var profileName = args["with"] ?? env.GetVariable("FDD_AGENT_WITH") ?? AgentProfile.Default;
        if (!AgentProfile.All.TryGetValue(profileName, out var profile))
        {
            await env.Error.WriteLineAsync($"fdd agent {args.Action}: unknown agent \"{profileName}\" for --with. Supported: {AgentProfile.Names}.");
            return (null, 2);
        }
        if (queues.Min(q => q.ClaimDuration) is var claim && timeout >= claim)
        {
            await env.Error.WriteLineAsync(
                $"fdd agent {args.Action}: --timeout must be shorter than a claim ({claim.TotalHours:0} hours, queue.claim-hours), or another developer could take the job while it runs.");
            return (null, 2);
        }

        if (await TemplateInstaller.ReadCodeFolder(projectDirectory, ct) is { } code)
        {
            await env.Error.WriteLineAsync(
                $"fdd agent {args.Action}: this folder holds only FDD's files; the code is in {code}. Agents work in a git worktree that needs both, " +
                "so this does not work from a separate folder. Move FDD into the codebase first (fdd adopt), or do the work in your own session.");
            return (null, 1);
        }

        var (topCode, top) = await Git.Run(projectDirectory, "rev-parse", "--show-toplevel");
        if (topCode != 0)
        {
            await env.Error.WriteLineAsync($"fdd agent {args.Action}: the project folder is not in a git repository. Each job works on its own branch.");
            return (null, 1);
        }
        var repository = Path.GetFullPath(top);
        var baseBranch = args["base"] ?? (await Git.Run(repository, "rev-parse", "--abbrev-ref", "HEAD")).Output;
        var agentsDirectory = Path.Combine(Path.GetDirectoryName(repository)!, Path.GetFileName(repository) + ".agents");
        Directory.CreateDirectory(agentsDirectory);
        var sessions = new List<SessionSetup>();
        foreach (var queue in queues)
            sessions.Add(await SessionSetup.Prepare(profile, queue, agentsDirectory, Slug(queue.AgentName), ct));
        // Claude Code runs only the tools it is allowed: the project's own test tool is one of them in a loop.
        var template = args["command"] ?? env.GetVariable("FDD_AGENT_COMMAND")
            ?? profile.Command + (profile.Name == "claude" ? string.Concat((allowedTools ?? []).Distinct().Select(t => " " + AgentProfile.ShellRules(t))) : "");
        return (new Workspace(new SessionRunner(env, profile, template, repository, projectDirectory, agentsDirectory, timeout), sessions, baseBranch), 0);
    }

    /// <summary>`fdd agent loop` (see AgentLoop) and `fdd agent hand-off` (see HandOffLoop): the same options and checks.</summary>
    private static async Task<int> Loop(
        CliArgs args, CliEnvironment env, IReadOnlyList<IAgentQueue> queues, string projectDirectory,
        Func<Guid, CancellationToken, Task<string?>>? give, CancellationToken ct)
    {
        var handOff = args.Action == HandOffAction;
        if (!TryInt(args["max-sessions"], handOff ? int.MaxValue : 50, 1, 1000, out var maxSessions) || !TryInt(args["hours"], handOff ? 0 : 8, 1, 168, out var hours)
            || !TryInt(args["timeout"], 60, 1, 24 * 60, out var minutes) || !TryInt(args["verify-timeout"], 15, 1, 24 * 60, out var verifyMinutes)
            || !TryInt(args["poll"], 60, 5, 3600, out var poll))
        {
            await env.Error.WriteLineAsync($"fdd agent {args.Action}: --max-sessions is 1 to 1000, --hours 1 to 168, --timeout and --verify-timeout 1 to 1440 minutes, --poll 5 to 3600 seconds.");
            return 2;
        }
        HandOffSettings? settings;
        try
        {
            settings = (await queues[0].HandOff(null, ct)).HandOff?.Settings;
        }
        catch (QueueUnavailableException e)
        {
            await env.Error.WriteLineAsync($"fdd agent {args.Action}: {e.Message}");
            return 1;
        }
        var test = args["verify"] ?? settings?.TestCommand;
        if (string.IsNullOrWhiteSpace(test) && !args.Has("no-verify"))
        {
            await env.Error.WriteLineAsync(
                $"fdd agent {args.Action}: give the command that builds and tests the project, for example --verify \"dotnet test\" or --verify \"npm test\". " +
                "To save it for the project, a human sets checks.test (/setup-project). It runs before code is merged. --no-verify trusts the agents instead.");
            return 2;
        }
        IReadOnlyList<IReadOnlyList<string>> checks = args.Has("no-verify") ? []
            : [.. new[] { test, args["style"] ?? settings?.StyleCommand }.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => Tokenize(c!))];

        var (work, exit) = await Prepare(args, env, queues, TimeSpan.FromMinutes(minutes), projectDirectory, ct, checks.Select(c => c[0]));
        if (work is null)
            return exit;
        if (await SetupReadiness.Gaps(projectDirectory, ct) is { Count: > 0 } gaps)
        {
            await env.Error.WriteLineAsync($"fdd agent {args.Action}: " + SetupReadiness.Explain(gaps));
            return 1;
        }
        if (LockAgents(work.Runner.AgentsDirectory) is not { } only)
        {
            return await AlreadyRuns(args, env, queues[0], work.Runner.AgentsDirectory, give, ct);
        }
        await using var _ = only;
        await File.WriteAllTextAsync(Path.Combine(work.Runner.AgentsDirectory, RunningFile), $"{args.Action} {args.Target}".Trim(), ct);
        var baseBranch = args["base"] ?? await MainBranch(work.Runner.Repository, settings?.MainBranch, work.BaseBranch);
        var profile = work.Runner.Profile;
        await env.Out.WriteLineAsync($"{string.Join(", ", queues.Select(q => q.AgentName))} with {profile.DisplayName}"
            + (profile.Tried ? "" : NotTried) + $", from {baseBranch}.");
        var limits = new LoopLimits(maxSessions, hours == 0 ? TimeSpan.MaxValue : TimeSpan.FromHours(hours), TimeSpan.FromMinutes(minutes), checks,
            TimeSpan.FromMinutes(verifyMinutes), settings?.FeatureBranches ?? true, args["base"] is not null);
        if (handOff)
        {
            var options = new HandOffOptions(args.Target, args.Has("once"), TimeSpan.FromSeconds(poll), args.Has("allow-missing-code"), give);
            return await new HandOffLoop(env, queues.Zip(work.Sessions).ToList(), work.Runner, baseBranch, limits, options, TimeProvider.System).Run(ct);
        }
        try
        {
            return await new AgentLoop(env, queues.Zip(work.Sessions).ToList(), work.Runner, baseBranch, limits, TimeProvider.System).Run(ct);
        }
        catch (QueueUnavailableException e)
        {
            await env.Error.WriteLineAsync($"fdd agent {args.Action}: {e.Message} Run the same command again to go on.");
            return 1;
        }
    }

    /// <summary>What the loop that holds the lock works on: the action, and the feature when one was named.</summary>
    private const string RunningFile = "loop.txt";

    /// <summary>The main branch: the project's setting, else the current one, unless that is a branch of FDD's own work.</summary>
    private static async Task<string> MainBranch(string repository, string? setting, string current)
    {
        if (!string.IsNullOrWhiteSpace(setting))
            return setting.Trim();
        if (current != "HEAD" && !current.StartsWith("fdd/", StringComparison.Ordinal))
            return current;
        var (code, remote) = await Git.Run(repository, "symbolic-ref", "--short", "refs/remotes/origin/HEAD");
        foreach (var name in new[] { code == 0 ? remote["origin/".Length..] : "main", "main", "master" })
        {
            if ((await Git.Run(repository, "rev-parse", "--verify", "--quiet", $"refs/heads/{name}")).ExitCode == 0)
                return name;
        }
        return current;
    }

    /// <summary>A loop works here already. When it is a hand-off of all features, a named one goes first in it.</summary>
    private static async Task<int> AlreadyRuns(
        CliArgs args, CliEnvironment env, IAgentQueue queue, string agentsDirectory, Func<Guid, CancellationToken, Task<string?>>? give, CancellationToken ct)
    {
        var file = Path.Combine(agentsDirectory, RunningFile);
        var running = File.Exists(file) ? await File.ReadAllTextAsync(file, ct) : "";
        if (args.Action != HandOffAction || args.Target is null || running != HandOffAction)
        {
            await env.Error.WriteLineAsync(
                $"fdd agent {args.Action}: {(running.Length > 0 ? $"fdd agent {running}" : "another fdd agent loop or hand-off")} works in this repository already. Stop it first.");
            return 1;
        }
        if (give is null)
        {
            await env.Error.WriteLineAsync($"fdd agent {args.Action}: a hand-off runs here already. To put the feature next in it, say /hand-off {args.Target} to your AI agent.");
            return 1;
        }
        var (view, problem) = await queue.HandOff(args.Target, ct);
        if (view?.Features.Single() is not { } feature || (problem = await give(feature.Id, ct)) is not null)
        {
            await env.Error.WriteLineAsync($"fdd agent {args.Action}: {problem}");
            return 1;
        }
        await env.Out.WriteLineAsync($"A hand-off runs here already. It takes {feature.Ref} \"{feature.Title}\" next.");
        return 0;
    }

    /// <summary>One loop for each repository: two of them would use the same worktrees. The file is free again when the process ends.</summary>
    private static FileStream? LockAgents(string agentsDirectory, bool shared = false)
    {
        try
        {
            // Several `fdd agent run` may work side by side, but none of them beside a loop: both would use the same worktrees.
            var path = Path.Combine(agentsDirectory, "loop.lock");
            return shared ? new FileStream(path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read)
                : new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    private const string NotTried = " (built from its documentation, not yet tried in a real run)";

    /// <summary>The job loop, the same in local and team mode: claim, worktree, session, clean up.</summary>
    private static async Task<int> Work(
        CliArgs args, CliEnvironment env, IAgentQueue queue, Limits limits, string projectDirectory, CancellationToken ct)
    {
        var (work, exit) = await Prepare(args, env, [queue], limits.Timeout, projectDirectory, ct);
        if (work is null)
            return exit;
        if (LockAgents(work.Runner.AgentsDirectory, shared: true) is not { } used)
            return await AlreadyRuns(args, env, queue, work.Runner.AgentsDirectory, give: null, ct);
        await using var inUse = used;
        var (runner, sessions, baseBranch) = work;
        var (profile, session) = (runner.Profile, sessions[0]);

        await env.Out.WriteLineAsync($"{queue.AgentName} with {profile.DisplayName}"
            + (profile.Tried ? "" : NotTried) + $": up to {limits.Jobs} job(s), {limits.Parallel} at a time, {limits.Timeout.TotalMinutes:0} minutes each, from {baseBranch}.");

        var claimGate = new SemaphoreSlim(1);
        var started = 0;
        var failures = 0;
        string? stopReason = null;
        var inFlight = new HashSet<Guid>(); // the agent's own claims come first: never give one job to two workers

        async Task Worker()
        {
            while (true)
            {
                Claimed? job;
                await claimGate.WaitAsync(ct);
                try
                {
                    if (started >= limits.Jobs || stopReason is not null)
                        return;
                    (job, var refused) = await queue.ClaimNext(inFlight, ct);
                    if (job is null)
                    {
                        stopReason ??= refused ?? "no job waits for this agent.";
                        return;
                    }
                    started++;
                    inFlight.Add(job.WorkItemId);
                }
                finally
                {
                    claimGate.Release();
                }

                bool ok;
                try
                {
                    (ok, _) = await runner.RunJob(job, queue, session, baseBranch, ct, prompt: null, removeWhenIn: baseBranch);
                }
                finally
                {
                    await claimGate.WaitAsync(CancellationToken.None);
                    inFlight.Remove(job.WorkItemId);
                    claimGate.Release();
                }
                if (!ok)
                    Interlocked.Increment(ref failures);
            }
        }

        await Task.WhenAll(Enumerable.Range(0, limits.Parallel).Select(_ => Worker()));
        await env.Out.WriteLineAsync($"Done: {started} job(s) run, {failures} with a problem."
            + (stopReason is not null ? $" Stopped: {stopReason}" : ""));
        return failures == 0 ? 0 : 1;
    }

    private static bool TryInt(string? raw, int fallback, int min, int max, out int value)
    {
        value = fallback;
        return raw is null || (int.TryParse(raw, out value) && value >= min && value <= max);
    }

    private static string Slug(string name) =>
        string.Concat(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');

    /// <summary>Splits a command line on spaces; double quotes keep spaces inside one argument.</summary>
    internal static List<string> Tokenize(string commandLine)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        var any = false;
        foreach (var c in commandLine)
        {
            if (c == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (any)
                    tokens.Add(current.ToString());
                current.Clear();
                any = false;
            }
            else
            {
                current.Append(c);
                any = true;
            }
        }
        if (any)
            tokens.Add(current.ToString());
        return tokens;
    }
}
