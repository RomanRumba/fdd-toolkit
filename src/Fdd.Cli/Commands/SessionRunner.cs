using Fdd.Core.Domain.WorkItems;

namespace Fdd.Cli.Commands;

/// <summary>Runs one agent session for one job, in a git worktree on the feature's own branch. Shared by run and loop.</summary>
internal sealed class SessionRunner(
    CliEnvironment env, AgentProfile profile, string template, string repository, string projectDirectory, string agentsDirectory, TimeSpan timeout)
{
    private readonly SemaphoreSlim _gitGate = new(1);
    private Task? _hooks;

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
            {
                var (inside, top) = await Git.Run(worktree, "rev-parse", "--show-toplevel");
                if (inside == 0 && SamePath(top, worktree))
                    return await OnBranch(worktree, branch) is { } wrong ? (null, wrong) : (worktree, null);
                // Git does not know the folder any more: another program held it open when it was removed. Nothing in it is lost.
                try
                {
                    Directory.Move(worktree, $"{worktree}-left-{DateTime.UtcNow:yyyyMMddHHmmss}");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return (null, $"{worktree} is left from an earlier run and is open in another program ({e.Message}) Close it, or delete the folder");
                }
            }
            await Git.Run(repository, "worktree", "prune"); // forgets a folder that somebody deleted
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

    /// <summary>
    /// The worktree must be on its branch: a session can have left it on a commit of its own. Its new commits then go to the
    /// branch, when they follow it. Returns why that is not possible, or null.
    /// </summary>
    private static async Task<string?> OnBranch(string worktree, string branch)
    {
        if ((await Git.Run(worktree, "symbolic-ref", "--quiet", "HEAD")).Output == $"refs/heads/{branch}")
            return null;
        if ((await Git.Run(worktree, "merge-base", "--is-ancestor", $"refs/heads/{branch}", "HEAD")).ExitCode == 0
            && (await Git.Run(worktree, "switch", "-C", branch)).ExitCode == 0)
            return null;
        return $"{worktree} is not on the branch {branch}, and its commits do not follow it. Look at them, then switch it to {branch}";
    }

    private static bool SamePath(string a, string b) => string.Equals(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>What is not committed in the worktree, without the skills and the MCP file that the runner put there.</summary>
    private static async Task<string> Uncommitted(string worktree, IReadOnlyList<string> ignored) => (await Git.Run(worktree,
        ["status", "--porcelain", "--untracked-files=normal", "--", ".", .. ignored.Select(p => $":(exclude){p}")])).Output;

    /// <summary>
    /// After a build, the reviewers must see what will be merged: files that the session did not commit are committed for it.
    /// A reviewer's own changes, such as the output of tests, are thrown away.
    /// </summary>
    private async Task Settle(string worktree, string reference, string job, bool wasClean, IReadOnlyList<string> ignored)
    {
        if (job == WorkItem.BuildJob)
        {
            await OnBranch(worktree, BranchOf(reference));
            if ((await Uncommitted(worktree, ignored)).Length == 0)
                return;
            await Git.Run(worktree, ["add", "--all", "--", ".", .. ignored.Select(p => $":(exclude){p}")]);
            await Git.Run(worktree, "-c", $"core.hooksPath={NoHooks}", "commit", "-m", $"{reference}: Files that the build session did not commit");
        }
        else if (WorkItem.IsPanelJob(job) && wasClean && (await Uncommitted(worktree, ignored)).Length > 0)
        {
            await Git.Run(worktree, "reset", "--hard");
            await Git.Run(worktree, ["clean", "-fd", .. ignored.SelectMany(p => new[] { "-e", p })]);
        }
    }

    private async Task<List<string>> Stash() =>
        [.. (await Git.Run(repository, "stash", "list", "--format=%H %gs")).Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>All worktrees share one stash, and git calls no hook when an entry is dropped. So lost entries are put back.</summary>
    private async Task KeepStash(List<string> before)
    {
        var now = await Stash();
        if (before.All(now.Contains))
            return;
        // Git can have kept the last entry without its place in the list, and then does not store it again: make the list anew.
        await Git.Run(repository, "update-ref", "-d", "refs/stash");
        foreach (var line in now.Except(before).Concat(before).Reverse())
        {
            var parts = line.Split(' ', 2);
            await Git.Run(repository, "stash", "store", "-m", parts.Length > 1 ? parts[1] : "stash", parts[0]);
        }
        await env.Out.WriteLineAsync("Entries of your git stash were gone after the session, so they are put back.");
    }

    /// <summary>A folder without hooks, for the runner's own commits: the project's checks run on them anyway.</summary>
    public string NoHooks => Path.Combine(agentsDirectory, "no-hooks").Replace('\\', '/');

    /// <param name="removeWhenIn">The feature's branch is removed when this branch holds all of it; null keeps it.</param>
    /// <returns>Whether the session ended well, and its log.</returns>
    public async Task<(bool Ok, string? Log)> RunJob(
        Claimed job, IAgentQueue queue, SessionSetup session, string baseBranch, CancellationToken ct, string? prompt, string? removeWhenIn)
    {
        var reference = WorkItem.RefFor(job.WorkItemId);
        var branch = BranchOf(reference);
        var log = LogPath(reference, job.Job);

        var (worktree, problem) = await EnsureWorktree(reference, baseBranch, ct);
        if (worktree is null)
        {
            await env.Error.WriteLineAsync($"{reference} {job.Job}: no worktree ({problem}). The job is released.");
            await queue.Release(job.WorkItemId, ct);
            return (false, null);
        }

        await env.Out.WriteLineAsync($"{reference} {job.Job}: \"{job.Title}\" on {branch}.");
        var wasClean = (await Uncommitted(worktree, session.Ignored)).Length == 0;
        var stash = await Stash();
        int? exitCode;
        try
        {
            exitCode = await RunSession(worktree, queue, session, prompt ?? profile.Prompt, job.WorkItemId.ToString(), job.Job, reference, log, ct);
        }
        catch (FileNotFoundException e)
        {
            await env.Error.WriteLineAsync($"{reference} {job.Job}: {e.Message} The job is released.");
            await queue.Release(job.WorkItemId, ct);
            await CleanUp(reference, removeWhenIn, session.Ignored, ct);
            return (false, null);
        }

        if (exitCode is null)
        {
            await queue.Comment(job.WorkItemId,
                $"The agent session for the {job.Job} job ran out of time after {timeout.TotalMinutes:0} minutes and was stopped. Its work is on the branch {branch}.", ct);
            await queue.Release(job.WorkItemId, ct);
        }

        await KeepStash(stash);
        if (exitCode == 0)
            await Settle(worktree, reference, job.Job, wasClean, session.Ignored);
        var kept = await CleanUp(reference, removeWhenIn, session.Ignored, ct);
        await env.Out.WriteLineAsync($"{reference} {job.Job}: "
            + (exitCode is null ? "stopped (time limit)" : $"ended with exit code {exitCode}")
            + kept + $". Log: {log}");
        return (exitCode == 0, log);
    }

    /// <summary>
    /// One session that checks the vision and plans, in a throw-away checkout of the vision's branch: what it changes
    /// in files is not kept, because all it decides is in the fdd server.
    /// </summary>
    public async Task<bool> RunVisionRound(string reference, IAgentQueue queue, SessionSetup session, string branch, CancellationToken ct)
    {
        var log = LogPath(reference, "round");
        var (checkout, problem) = await Checkout("vision", branch, ct);
        if (checkout is null)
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

    /// <summary>A clean checkout of a commit or branch, on no branch. Another folder name is used while a program still holds the last one open.</summary>
    public async Task<(string? Folder, string? Problem)> Checkout(string name, string commit, CancellationToken ct)
    {
        var folder = "";
        for (var i = 1; i <= 9; i++)
        {
            folder = Path.Combine(agentsDirectory, i == 1 ? name : $"{name}-{i}");
            await RemoveCheckout(folder); // one that a stopped run left
            if (!Directory.Exists(folder))
                break;
        }
        await _gitGate.WaitAsync(ct);
        try
        {
            var (code, output) = await Git.Run(repository, "worktree", "add", "--force", "--detach", folder, commit);
            return code == 0 ? (folder, null) : (null, $"no checkout of {commit} ({output}).");
        }
        finally
        {
            _gitGate.Release();
        }
    }

    /// <summary>
    /// On Windows, git cannot delete a folder that a program still uses, but forgets it: later calls would fail on it. So
    /// what is left is deleted here, when that is possible now.
    /// </summary>
    private async Task RemoveWorktree(string folder)
    {
        if (!Directory.Exists(folder))
            return;
        await Git.Run(repository, "worktree", "remove", "--force", folder);
        if (Directory.Exists(folder))
            await Git.Run(repository, "worktree", "prune");
        for (var attempt = 0; attempt < 3 && Directory.Exists(folder); attempt++)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                    File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(200);
            }
        }
    }

    public async Task RemoveCheckout(string folder)
    {
        await _gitGate.WaitAsync(CancellationToken.None);
        try
        {
            await RemoveWorktree(folder);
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
        var exitCode = await env.RunAgentSession(new AgentSession(command, workingDirectory, log, timeout, await Variables(session, workItemId.Length == 0 ? null : BranchOf(reference), job == WorkItem.CompleteJob || WorkItem.IsPanelJob(job), ct)), ct);

        if (writtenConfig is not null && File.Exists(writtenConfig))
            File.Delete(writtenConfig); // the agent's MCP file is the runner's, not the agent's work
        return exitCode;
    }

    /// <summary>
    /// The session's variables. When an AI agent started the runner, Claude Code would see that it runs inside itself
    /// and could refuse to start, so the variable that says so is emptied. Its git changes only the session's own branch.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, string>> Variables(SessionSetup session, string? branch, bool reviewed, CancellationToken ct)
    {
        var variables = new Dictionary<string, string>(session.Environment);
        await (_hooks ??= GitGuard.Prepare(repository, agentsDirectory, ct));
        foreach (var (name, value) in GitGuard.Variables(agentsDirectory, branch, reviewed))
            variables[name] = value;
        if (env.GetVariable(NestedClaude) is not null)
            variables[NestedClaude] = "";
        return variables;
    }

    private const string NestedClaude = "CLAUDECODE";

    /// <summary>Removes a clean worktree, and its branch when it holds nothing new. Says what was kept.</summary>
    public async Task<string> CleanUp(string reference, string? baseBranch, IReadOnlyList<string> ignored, CancellationToken ct)
    {
        var branch = BranchOf(reference);
        var worktree = WorktreeOf(reference);
        await _gitGate.WaitAsync(ct);
        try
        {
            if (Directory.Exists(worktree))
            {
                // The skills the runner copied in and the agent's MCP file are not the agent's work.
                if ((await Git.Run(worktree, "rev-parse", "--show-toplevel")) is not (0, var top) || !SamePath(top, worktree))
                    return $"; {worktree} is not a git worktree any more";
                if (await OnBranch(worktree, branch) is { } wrong)
                    return $"; {wrong}";
                if ((await Uncommitted(worktree, ignored)).Length > 0)
                    return $"; uncommitted changes kept in {worktree}";
                await RemoveWorktree(worktree);
            }
            if (baseBranch is null)
                return $"; its commits are on {branch}";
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
