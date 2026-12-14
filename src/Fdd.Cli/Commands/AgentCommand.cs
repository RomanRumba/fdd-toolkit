using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.People.Commands.AddPerson;
using Fdd.Core.Features.People.Queries.ListPeople;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.ReleaseJob;
using Fdd.Core.Features.WorkItems.Queries.FindNextJob;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd agent`: AI agents that work the FDD queue on their own, in local mode. `add` and `list` act as the project's
/// local person from .mcp.json; `run` claims jobs as the agent and starts one agent session for each job, in a git
/// worktree on its own branch.
/// </summary>
internal static class AgentCommand
{
    /// <summary>Claude Code, headless, with only the fdd server, file edits and git allowed.</summary>
    public const string DefaultCommand =
        "claude -p \"/agent-work {workItemId}\" --mcp-config \"{mcpConfig}\" --strict-mcp-config " +
        "--permission-mode acceptEdits --allowedTools \"mcp__fdd\" \"Bash(git:*)\"";

    public const string Help =
        """
        fdd agent add  --name <name> [--email <email>] [--roles developer,senior-developer]
        fdd agent list
        fdd agent run  [--agent <name, email or id>] [--jobs 1] [--parallel 1] [--timeout 60]
                       [--base <branch>] [--command "<command line>"]

          AI agents are people of kind agent. They never add features or confirm completion, and the
          project's agents.* settings say which other steps they may do. Local mode only; on a team
          server, add agents with add_person (agent: true) and give each a token.

          add       Adds an agent to the project. Default email: <name>@agents.local; default role: developer.
          list      Lists the project's agents.
          run       Takes up to --jobs jobs from the queue for one agent, --parallel at a time. For each job it
                    claims the job as the agent, makes a git worktree on the branch fdd/<ref> next to the
                    repository (<repository>.agents/), and starts an agent session there with the agent's own
                    MCP config. A session that runs longer than --timeout minutes is stopped and its job released.
                    The worktree is removed when the session left no uncommitted changes; a branch with
                    commits stays for a human to review and merge. Logs: <repository>.agents/logs/.

          --command The session's command line. {workItemId}, {job}, {ref} and {mcpConfig} are filled in.
                    Default (Claude Code, which must be on the PATH):
                    claude -p "/agent-work {workItemId}" --mcp-config "{mcpConfig}" --strict-mcp-config
                      --permission-mode acceptEdits --allowedTools "mcp__fdd" "Bash(git:*)"
                    Add the build and test commands your project needs to --allowedTools. FDD_AGENT_COMMAND
                    sets it too.
          --dir     The project folder. Default: the current folder.

          A different agent reviews the code an agent built: run one agent that builds and one that reviews.
        """;

    public static async Task<int> Run(CliArgs args, string? action, CliEnvironment env, CancellationToken ct)
    {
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
        var projectDirectory = Path.GetFullPath(args["dir"] ?? env.CurrentDirectory);
        return action switch
        {
            "add" => await Add(args, env, services, ct),
            "list" => await List(env, services, ct),
            "run" => await RunAgent(args, env, services, projectDirectory, database, projectId, ct),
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

        var added = await Send(services, new AddPersonCommand(name, email, roles, null, Agent: true), ct);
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
        var agents = await Agents(services, ct);
        if (agents.Count == 0)
            await env.Out.WriteLineAsync("No agents in this project. Add one with fdd agent add --name <name>.");
        foreach (var agent in agents)
            await env.Out.WriteLineAsync($"{agent.Name} <{agent.Email}>  {string.Join(", ", agent.Roles)}  {agent.Id}");
        return 0;
    }

    private static async Task<int> RunAgent(
        CliArgs args, CliEnvironment env, ServiceProvider services, string projectDirectory,
        DatabaseSettings database, Guid projectId, CancellationToken ct)
    {
        // Which agent.
        var agents = await Agents(services, ct);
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

        // Limits.
        if (!TryInt(args["jobs"], 1, 1, 100, out var maxJobs) || !TryInt(args["parallel"], 1, 1, 8, out var parallel)
            || !TryInt(args["timeout"], 60, 1, 24 * 60, out var timeoutMinutes))
        {
            await env.Error.WriteLineAsync("fdd agent run: --jobs is 1 to 100, --parallel 1 to 8, --timeout 1 to 1440 minutes.");
            return 2;
        }
        var timeout = TimeSpan.FromMinutes(timeoutMinutes);
        Fdd.Core.Settings.ProjectSettings settings;
        await using (var scope = services.CreateAsyncScope())
            settings = Fdd.Core.Settings.ProjectSettings.From(await scope.ServiceProvider.GetRequiredService<FddDbContext>().Settings
                .Where(s => s.ProjectId == projectId)
                .ToDictionaryAsync(s => s.Key, s => s.Value, ct));
        if (timeout >= settings.ClaimDuration)
        {
            await env.Error.WriteLineAsync(
                $"fdd agent run: --timeout must be shorter than a claim ({settings.ClaimDuration.TotalHours:0} hours, queue.claim-hours), or another developer could take the job while it runs.");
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
        var mcpConfig = Path.Combine(agentsDirectory, $"mcp-{agent.Id:N}.json");
        if (new McpJsonFile(projectDirectory).FddConfigActingAs(agent.Id) is not { } config)
        {
            await env.Error.WriteLineAsync("fdd agent run: the fdd entry in .mcp.json has no --person. Run fdd init --force.");
            return 1;
        }
        await File.WriteAllTextAsync(mcpConfig, config, ct);
        var template = args["command"] ?? env.GetVariable("FDD_AGENT_COMMAND") ?? DefaultCommand;

        await env.Out.WriteLineAsync($"{agent.Name}: up to {maxJobs} job(s), {parallel} at a time, {timeoutMinutes} minutes each, from {baseBranch}.");

        await using var asAgent = CliServices.For(database, projectId, agent.Id, env.ConfigureServices);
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
                    if (started >= maxJobs || stopReason is not null)
                        return;
                    (job, var refused) = await ClaimNext(asAgent, inFlight, ct);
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
                    ok = await RunJob(job, env, asAgent, repository, projectDirectory, baseBranch, agentsDirectory,
                        mcpConfig, template, timeout, gitGate, ct);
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

        await Task.WhenAll(Enumerable.Range(0, parallel).Select(_ => Worker()));
        await env.Out.WriteLineAsync($"Done: {started} job(s) run, {failures} with a problem."
            + (stopReason is not null ? $" Stopped: {stopReason}" : ""));
        return failures == 0 ? 0 : 1;
    }

    private sealed record Claimed(Guid WorkItemId, string Title, string Job);

    /// <summary>The next job this agent may do, claimed as the agent; or why there is none.</summary>
    private static async Task<(Claimed? Job, string? Refused)> ClaimNext(ServiceProvider asAgent, IReadOnlySet<Guid> skip, CancellationToken ct)
    {
        await using var scope = asAgent.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
        string? refused = null;
        foreach (var next in (await dispatcher.Query(new FindNextJobQuery(), ct)).Jobs.Where(j => !skip.Contains(j.WorkItemId)))
        {
            var claimed = await dispatcher.Send(new ClaimJobCommand(next.WorkItemId, next.Job), ct);
            if (claimed.IsSuccess)
                return (new Claimed(next.WorkItemId, next.Title, next.Job), null);
            refused ??= claimed.Error.Message;
        }
        return (null, refused);
    }

    private static async Task<bool> RunJob(
        Claimed job, CliEnvironment env, ServiceProvider asAgent, string repository, string projectDirectory,
        string baseBranch, string agentsDirectory, string mcpConfig, string template, TimeSpan timeout,
        SemaphoreSlim gitGate, CancellationToken ct)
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
                    await Release(asAgent, job.WorkItemId, ct);
                    return false;
                }
            }
        }
        finally
        {
            gitGate.Release();
        }

        // The skills, when the repository does not hold them: the session follows /agent-work.
        var skills = Path.Combine(projectDirectory, ".claude", "skills");
        var worktreeSkills = Path.Combine(worktree, Path.GetRelativePath(repository, skills));
        if (Directory.Exists(skills) && !File.Exists(Path.Combine(worktreeSkills, "agent-work", "SKILL.md")))
            CopyDirectory(skills, worktreeSkills);
        var workingDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(worktree, Path.GetRelativePath(repository, projectDirectory))));

        var command = Tokenize(template).Select(t => t
            .Replace("{workItemId}", job.WorkItemId.ToString(), StringComparison.Ordinal)
            .Replace("{job}", job.Job, StringComparison.Ordinal)
            .Replace("{ref}", reference, StringComparison.Ordinal)
            .Replace("{mcpConfig}", mcpConfig, StringComparison.Ordinal)).ToList();

        await env.Out.WriteLineAsync($"{reference} {job.Job}: \"{job.Title}\" on {branch}.");
        int? exitCode;
        try
        {
            exitCode = await env.RunAgentSession(new AgentSession(command, workingDirectory, log, timeout), ct);
        }
        catch (FileNotFoundException e)
        {
            await env.Error.WriteLineAsync($"{reference} {job.Job}: {e.Message} The job is released.");
            await Release(asAgent, job.WorkItemId, ct);
            await CleanUp(repository, worktree, branch, baseBranch, gitGate, ct);
            return false;
        }

        if (exitCode is null)
        {
            await Comment(asAgent, job.WorkItemId,
                $"The agent session for the {job.Job} job ran out of time after {timeout.TotalMinutes:0} minutes and was stopped. Its work is on the branch {branch}.", ct);
            await Release(asAgent, job.WorkItemId, ct);
        }

        var kept = await CleanUp(repository, worktree, branch, baseBranch, gitGate, ct);
        await env.Out.WriteLineAsync($"{reference} {job.Job}: "
            + (exitCode is null ? "stopped (time limit)" : $"ended with exit code {exitCode}")
            + kept + $". Log: {log}");
        return exitCode == 0;
    }

    /// <summary>Removes a clean worktree, and its branch when it holds nothing new. Says what was kept.</summary>
    private static async Task<string> CleanUp(
        string repository, string worktree, string branch, string baseBranch, SemaphoreSlim gitGate, CancellationToken ct)
    {
        await gitGate.WaitAsync(ct);
        try
        {
            if (!Directory.Exists(worktree))
                return "";
            var (_, status) = await Git.Run(worktree, "status", "--porcelain", "--untracked-files=normal", "--", ".", ":(exclude).claude");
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

    private static async Task Release(ServiceProvider asAgent, Guid workItemId, CancellationToken ct) =>
        await Send(asAgent, new ReleaseJobCommand(workItemId), ct);

    private static async Task Comment(ServiceProvider asAgent, Guid workItemId, string text, CancellationToken ct) =>
        await Send(asAgent, new AddCommentCommand(workItemId, text), ct);

    private static async Task<IReadOnlyList<PersonSummary>> Agents(ServiceProvider services, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var people = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new ListPeopleQuery(), ct);
        return people.People.Where(p => p.IsAgent).ToList();
    }

    private static async Task<TResult> Send<TResult>(ServiceProvider services, ICommand<TResult> command, CancellationToken ct)
        where TResult : Result, IFailable<TResult>
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, ct);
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
