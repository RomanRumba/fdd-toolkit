using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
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
        fdd agent run  [--agent <name, email or id>] [--jobs 1] [--parallel 1] [--timeout 60]
                       [--base <branch>] [--with <ai agent>] [--command "<command line>"]
        fdd agent run  --url <team server> [--token-file <file>] [same options, without --agent]

          AI agents are people of kind agent. They never add features or confirm completion, and the
          project's agents.* settings say which other steps they may do.

          add       Adds an agent to the project (local mode). Default email: <name>@agents.local;
                    default role: developer. On a team server, add agents with add_person (agent: true)
                    and make each a token with fdd token create on the server.
          list      Lists the project's agents (local mode).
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

          --with    The AI agent CLI that does the jobs: claude (default), codex, gemini, copilot, cursor or
                    opencode. It must be on the PATH. Each gets the fdd server in its own way, acting as the
                    agent, and the token only in its environment. FDD_AGENT_WITH sets it too. Only claude
                    has been tried in a real run; the others are built from their documentation.
          --command The session's command line, to change the agent's default: {prompt}, {workItemId}, {job},
                    {ref}, {mcpConfig} (the agent's config file) and {mcpOptions} (codex) are filled in.
                    Default for claude:
                    claude -p "{prompt}" --mcp-config "{mcpConfig}" --strict-mcp-config
                      --permission-mode acceptEdits --allowedTools "mcp__fdd" "Bash(git:*)"
                    Add the build and test commands your project needs to the agent's allowed tools.
                    FDD_AGENT_COMMAND sets it too.
          --dir     The project folder. Default: the current folder.

          A different agent reviews the code an agent built: run one agent that builds and one that reviews.
        """;

    public static async Task<int> Run(CliArgs args, string? action, CliEnvironment env, CancellationToken ct)
    {
        var projectDirectory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);

        // Team mode: the server from --url, or the http entry in .mcp.json. The agent signs in with its own token.
        var teamUrl = args["url"] ?? new McpJsonFile(projectDirectory).ReadFddUrl();
        if (teamUrl is not null)
        {
            if (action != "run")
            {
                await env.Error.WriteLineAsync(
                    $"fdd agent {action}: on a team server, add agents with add_person (agent: true), and make each a token with fdd token create on the server.");
                return action is "add" or "list" ? 1 : await Usage(env);
            }
            return await RunTeam(args, env, projectDirectory, teamUrl, ct);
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
            _ => await Usage(env),
        };
    }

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

    private static async Task<int> RunTeam(CliArgs args, CliEnvironment env, string projectDirectory, string url, CancellationToken ct)
    {
        if (JoinCommand.ServerUrl(url) is not { } server)
        {
            await env.Error.WriteLineAsync($"fdd agent run: \"{url}\" is not an http or https url.");
            return 2;
        }
        if (await ReadLimits(args, env) is not { } limits)
            return 2;

        // The agent's token: from a file (--token-file) or FDD_AGENT_TOKEN, never from the command line.
        string? token;
        if (args["token-file"] is { } file)
        {
            var path = Path.GetFullPath(file, projectDirectory);
            if (!File.Exists(path))
            {
                await env.Error.WriteLineAsync($"fdd agent run: the token file {path} does not exist.");
                return 1;
            }
            token = (await File.ReadAllTextAsync(path, ct)).Trim();
        }
        else
        {
            token = env.GetVariable(TeamAgentQueue.TokenVariable)?.Trim();
        }
        if (string.IsNullOrEmpty(token))
        {
            await env.Error.WriteLineAsync(
                $"fdd agent run: team mode needs the agent's own token. Set {TeamAgentQueue.TokenVariable}, or give --token-file <file>. " +
                "The server admin makes it with fdd token create --email <agent's email>.");
            return 1;
        }

        var (queue, problem) = await TeamAgentQueue.Connect(server, token, env, ct);
        if (queue is null)
        {
            await env.Error.WriteLineAsync($"fdd agent run: {problem}");
            return 1;
        }
        await using (queue)
        {
            await env.Out.WriteLineAsync($"Team server {server}, signed in as the agent {queue.AgentName}.");
            return await Work(args, env, queue, limits, projectDirectory, ct);
        }
    }

    /// <summary>The job loop, the same in local and team mode: claim, worktree, session, clean up.</summary>
    private static async Task<int> Work(
        CliArgs args, CliEnvironment env, IAgentQueue queue, Limits limits, string projectDirectory, CancellationToken ct)
    {
        var profileName = args["with"] ?? env.GetVariable("FDD_AGENT_WITH") ?? AgentProfile.Default;
        if (!AgentProfile.All.TryGetValue(profileName, out var profile))
        {
            await env.Error.WriteLineAsync($"fdd agent run: unknown agent \"{profileName}\" for --with. Supported: {AgentProfile.Names}.");
            return 2;
        }
        if (limits.Timeout >= queue.ClaimDuration)
        {
            await env.Error.WriteLineAsync(
                $"fdd agent run: --timeout must be shorter than a claim ({queue.ClaimDuration.TotalHours:0} hours, queue.claim-hours), or another developer could take the job while it runs.");
            return 2;
        }

        // The repository, the base branch and the agent's own MCP config.
        var (topCode, top) = await Git.Run(projectDirectory, "rev-parse", "--show-toplevel");
        if (topCode != 0)
        {
            await env.Error.WriteLineAsync("fdd agent run: the project folder is not in a git repository. Each job works on its own branch.");
            return 1;
        }
        var repository = Path.GetFullPath(top);
        var baseBranch = args["base"] ?? (await Git.Run(repository, "rev-parse", "--abbrev-ref", "HEAD")).Output;
        var agentsDirectory = Path.Combine(Path.GetDirectoryName(repository)!, Path.GetFileName(repository) + ".agents");
        Directory.CreateDirectory(agentsDirectory);
        var session = await SessionSetup.Prepare(profile, queue, agentsDirectory, Slug(queue.AgentName), ct);
        var template = args["command"] ?? env.GetVariable("FDD_AGENT_COMMAND") ?? profile.Command;

        await env.Out.WriteLineAsync($"{queue.AgentName} with {profile.DisplayName}"
            + (profile.Tried ? "" : " (built from its documentation, not yet tried in a real run)") + ": up to {limits.Jobs} job(s), {limits.Parallel} at a time, {limits.Timeout.TotalMinutes:0} minutes each, from {baseBranch}.");

        var claimGate = new SemaphoreSlim(1);
        var gitGate = new SemaphoreSlim(1);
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
                    ok = await RunJob(job, env, queue, profile, session, repository, projectDirectory, baseBranch, agentsDirectory,
                        template, limits.Timeout, gitGate, ct);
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

    private static async Task<bool> RunJob(
        Claimed job, CliEnvironment env, IAgentQueue queue, AgentProfile profile, SessionSetup session,
        string repository, string projectDirectory, string baseBranch, string agentsDirectory, string template,
        TimeSpan timeout, SemaphoreSlim gitGate, CancellationToken ct)
    {
        var reference = WorkItem.RefFor(job.WorkItemId);
        var name = reference.ToLowerInvariant();
        var branch = $"fdd/{name}";
        var worktree = Path.Combine(agentsDirectory, name);
        var log = Path.Combine(agentsDirectory, "logs", $"{name}-{job.Job}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.log");

        // A worktree on the item's branch: a new branch from the base, or the one an earlier job left.
        await gitGate.WaitAsync(ct);
        try
        {
            if (!Directory.Exists(worktree))
            {
                var exists = (await Git.Run(repository, "rev-parse", "--verify", "--quiet", $"refs/heads/{branch}")).ExitCode == 0;
                var (code, output) = exists
                    ? await Git.Run(repository, "worktree", "add", worktree, branch)
                    : await Git.Run(repository, "worktree", "add", "-b", branch, worktree, baseBranch);
                if (code != 0)
                {
                    await env.Error.WriteLineAsync($"{reference} {job.Job}: no worktree ({output}). The job is released.");
                    await queue.Release(job.WorkItemId, ct);
                    return false;
                }
            }
        }
        finally
        {
            gitGate.Release();
        }

        // The skills, when the repository does not hold them: the session follows the agent-work skill.
        var skills = Path.Combine(projectDirectory, profile.SkillsDirectory);
        var worktreeSkills = Path.Combine(worktree, Path.GetRelativePath(repository, skills));
        if (Directory.Exists(skills) && !File.Exists(Path.Combine(worktreeSkills, "agent-work", "SKILL.md")))
            CopyDirectory(skills, worktreeSkills);
        var workingDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(worktree, Path.GetRelativePath(repository, projectDirectory))));

        // Agents that read only their project file get it in the worktree, hidden from git.
        var writtenConfig = profile.SessionMcp == SessionMcp.ProjectFile
            ? await SessionSetup.WriteIntoWorktree(profile, queue.SessionServer, worktree, workingDirectory, gitGate, ct)
            : null;

        var command = Tokenize(template)
            .SelectMany(t => t == "{mcpOptions}" ? session.Options : [t])
            .Select(t => t
                .Replace("{prompt}", profile.Prompt, StringComparison.Ordinal)
                .Replace("{workItemId}", job.WorkItemId.ToString(), StringComparison.Ordinal)
                .Replace("{job}", job.Job, StringComparison.Ordinal)
                .Replace("{ref}", reference, StringComparison.Ordinal)
                .Replace("{mcpConfig}", session.ConfigFile ?? "", StringComparison.Ordinal)).ToList();

        await env.Out.WriteLineAsync($"{reference} {job.Job}: \"{job.Title}\" on {branch}.");
        int? exitCode;
        try
        {
            exitCode = await env.RunAgentSession(
                new AgentSession(command, workingDirectory, log, timeout, session.Environment), ct);
        }
        catch (FileNotFoundException e)
        {
            await env.Error.WriteLineAsync($"{reference} {job.Job}: {e.Message} The job is released.");
            await queue.Release(job.WorkItemId, ct);
            await CleanUp(repository, worktree, branch, baseBranch, session.Ignored, gitGate, ct);
            return false;
        }

        if (writtenConfig is not null && File.Exists(writtenConfig))
            File.Delete(writtenConfig); // the agent's MCP file is the runner's, not the agent's work

        if (exitCode is null)
        {
            await queue.Comment(job.WorkItemId,
                $"The agent session for the {job.Job} job ran out of time after {timeout.TotalMinutes:0} minutes and was stopped. Its work is on the branch {branch}.", ct);
            await queue.Release(job.WorkItemId, ct);
        }

        var kept = await CleanUp(repository, worktree, branch, baseBranch, session.Ignored, gitGate, ct);
        await env.Out.WriteLineAsync($"{reference} {job.Job}: "
            + (exitCode is null ? "stopped (time limit)" : $"ended with exit code {exitCode}")
            + kept + $". Log: {log}");
        return exitCode == 0;
    }

    /// <summary>Removes a clean worktree, and its branch when it holds nothing new. Says what was kept.</summary>
    private static async Task<string> CleanUp(
        string repository, string worktree, string branch, string baseBranch, IReadOnlyList<string> ignored,
        SemaphoreSlim gitGate, CancellationToken ct)
    {
        await gitGate.WaitAsync(ct);
        try
        {
            if (!Directory.Exists(worktree))
                return "";
            // The skills the runner copied in and the agent's MCP file are not the agent's work.
            var (_, status) = await Git.Run(worktree,
                ["status", "--porcelain", "--untracked-files=normal", "--", ".", .. ignored.Select(p => $":(exclude){p}")]);
            if (status.Length > 0)
                return $"; uncommitted changes kept in {worktree}";
            await Git.Run(repository, "worktree", "remove", "--force", worktree);
            var (_, ahead) = await Git.Run(repository, "rev-list", "--count", $"{baseBranch}..{branch}");
            if (ahead == "0")
            {
                await Git.Run(repository, "branch", "-D", branch);
                return "";
            }
            return $"; {ahead} commit(s) on {branch} for review";
        }
        finally
        {
            gitGate.Release();
        }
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

    private static void CopyDirectory(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
