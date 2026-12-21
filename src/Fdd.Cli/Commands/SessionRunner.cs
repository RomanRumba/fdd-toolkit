using Fdd.Core.Domain.WorkItems;

namespace Fdd.Cli.Commands;

/// <summary>Runs one agent session for one job, in a git worktree on the feature's own branch. Shared by run and loop.</summary>
internal sealed class SessionRunner(
    CliEnvironment env, AgentProfile profile, string template, string repository, string projectDirectory, string agentsDirectory, TimeSpan timeout)
{
    private readonly SemaphoreSlim _gitGate = new(1);

    public AgentProfile Profile => profile;
    public string Repository => repository;
    public string AgentsDirectory => agentsDirectory;

    public static string BranchOf(string reference) => $"fdd/{reference.ToLowerInvariant()}";

    public string LogPath(string reference, string job) =>
        Path.Combine(agentsDirectory, "logs", $"{reference.ToLowerInvariant()}-{job}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.log");

    /// <summary>The project folder in a worktree: the project can be a subfolder of the repository.</summary>
    public string ProjectIn(string worktree) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(worktree, Path.GetRelativePath(repository, projectDirectory))));

    private string WorktreeOf(string reference) => Path.Combine(agentsDirectory, reference.ToLowerInvariant());

    /// <summary>A worktree on the item's branch: a new branch from the base, or the one an earlier job left.</summary>
    public async Task<(string? Worktree, string? Problem)> EnsureWorktree(string reference, string baseBranch, CancellationToken ct)
    {
        var branch = BranchOf(reference);
        var worktree = WorktreeOf(reference);
        await _gitGate.WaitAsync(ct);
        try
        {
            if (Directory.Exists(worktree))
                return (worktree, null);
            var exists = (await Git.Run(repository, "rev-parse", "--verify", "--quiet", $"refs/heads/{branch}")).ExitCode == 0;
            var (code, output) = exists
                ? await Git.Run(repository, "worktree", "add", worktree, branch)
                : await Git.Run(repository, "worktree", "add", "-b", branch, worktree, baseBranch);
            return code == 0 ? (worktree, null) : (null, output);
        }
        finally
        {
            _gitGate.Release();
        }
    }

    public async Task<bool> RunJob(Claimed job, IAgentQueue queue, SessionSetup session, string baseBranch, CancellationToken ct)
    {
        var reference = WorkItem.RefFor(job.WorkItemId);
        var branch = BranchOf(reference);
        var log = LogPath(reference, job.Job);

        var (worktree, problem) = await EnsureWorktree(reference, baseBranch, ct);
        if (worktree is null)
        {
            await env.Error.WriteLineAsync($"{reference} {job.Job}: no worktree ({problem}). The job is released.");
            await queue.Release(job.WorkItemId, ct);
            return false;
        }

        await env.Out.WriteLineAsync($"{reference} {job.Job}: \"{job.Title}\" on {branch}.");
        int? exitCode;
        try
        {
            exitCode = await RunSession(worktree, queue, session, profile.Prompt, job.WorkItemId.ToString(), job.Job, reference, log, ct);
        }
        catch (FileNotFoundException e)
        {
            await env.Error.WriteLineAsync($"{reference} {job.Job}: {e.Message} The job is released.");
            await queue.Release(job.WorkItemId, ct);
            await CleanUp(reference, baseBranch, session.Ignored, ct);
            return false;
        }

        if (exitCode is null)
        {
            await queue.Comment(job.WorkItemId,
                $"The agent session for the {job.Job} job ran out of time after {timeout.TotalMinutes:0} minutes and was stopped. Its work is on the branch {branch}.", ct);
            await queue.Release(job.WorkItemId, ct);
        }

        var kept = await CleanUp(reference, baseBranch, session.Ignored, ct);
        await env.Out.WriteLineAsync($"{reference} {job.Job}: "
            + (exitCode is null ? "stopped (time limit)" : $"ended with exit code {exitCode}")
            + kept + $". Log: {log}");
        return exitCode == 0;
    }

    /// <summary>
    /// One session that checks the vision and plans, in a throw-away checkout of the vision's branch: what it changes
    /// in files is not kept, because all it decides is in the fdd server.
    /// </summary>
    public async Task<bool> RunVisionRound(string reference, IAgentQueue queue, SessionSetup session, string branch, CancellationToken ct)
    {
        var checkout = Path.Combine(agentsDirectory, "vision");
        var log = LogPath(reference, "round");
        if (await Checkout(checkout, branch, ct) is { } problem)
        {
            await env.Error.WriteLineAsync($"{reference}: {problem}");
            return false;
        }
        try
        {
            var exitCode = await RunSession(checkout, queue, session, profile.VisionPrompt, "", "vision", reference, log, ct);
            await env.Out.WriteLineAsync($"{reference} round: "
                + (exitCode is null ? "stopped (time limit)" : $"ended with exit code {exitCode}") + $". Log: {log}");
            return exitCode == 0;
        }
        catch (FileNotFoundException e)
        {
            await env.Error.WriteLineAsync($"{reference}: {e.Message}");
            return false;
        }
        finally
        {
            await RemoveCheckout(checkout);
        }
    }

    /// <summary>A clean checkout of a commit or branch, on no branch. Returns why it failed, or null.</summary>
    public async Task<string?> Checkout(string folder, string commit, CancellationToken ct)
    {
        await RemoveCheckout(folder); // one that a stopped run left
        await _gitGate.WaitAsync(ct);
        try
        {
            var (code, output) = await Git.Run(repository, "worktree", "add", "--detach", folder, commit);
            return code == 0 ? null : $"no checkout of {commit} ({output}).";
        }
        finally
        {
            _gitGate.Release();
        }
    }

    public async Task RemoveCheckout(string folder)
    {
        await _gitGate.WaitAsync(CancellationToken.None);
        try
        {
            if (Directory.Exists(folder))
                await Git.Run(repository, "worktree", "remove", "--force", folder);
        }
        finally
        {
            _gitGate.Release();
        }
    }

    /// <summary>Starts the session in the worktree: its exit code, or null when it ran out of time.</summary>
    private async Task<int?> RunSession(
        string worktree, IAgentQueue queue, SessionSetup session, string prompt, string workItemId, string job, string reference,
        string log, CancellationToken ct)
    {
        // The skills, when the repository does not hold them: the session follows the agent-work skill.
        var skills = Path.Combine(projectDirectory, profile.SkillsDirectory);
        var worktreeSkills = Path.Combine(worktree, Path.GetRelativePath(repository, skills));
        if (Directory.Exists(skills) && !File.Exists(Path.Combine(worktreeSkills, "agent-work", "SKILL.md")))
            CopyDirectory(skills, worktreeSkills);
        var workingDirectory = ProjectIn(worktree);

        // Agents that read only their project file get it in the worktree, hidden from git.
        var writtenConfig = profile.SessionMcp == SessionMcp.ProjectFile
            ? await SessionSetup.WriteIntoWorktree(profile, queue.SessionServer, worktree, workingDirectory, _gitGate, ct)
            : null;

        var command = AgentCommand.Tokenize(template)
            .SelectMany(t => t == "{mcpOptions}" ? session.Options : [t])
            .Select(t => t
                .Replace("{prompt}", prompt, StringComparison.Ordinal)
                .Replace("{workItemId}", workItemId, StringComparison.Ordinal)
                .Replace("{job}", job, StringComparison.Ordinal)
                .Replace("{ref}", reference, StringComparison.Ordinal)
                .Replace("{mcpConfig}", session.ConfigFile ?? "", StringComparison.Ordinal)).ToList();
        var exitCode = await env.RunAgentSession(new AgentSession(command, workingDirectory, log, timeout, session.Environment), ct);

        if (writtenConfig is not null && File.Exists(writtenConfig))
            File.Delete(writtenConfig); // the agent's MCP file is the runner's, not the agent's work
        return exitCode;
    }

    /// <summary>Removes a clean worktree, and its branch when it holds nothing new. Says what was kept.</summary>
    public async Task<string> CleanUp(string reference, string baseBranch, IReadOnlyList<string> ignored, CancellationToken ct)
    {
        var branch = BranchOf(reference);
        var worktree = WorktreeOf(reference);
        await _gitGate.WaitAsync(ct);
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
            _gitGate.Release();
        }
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
