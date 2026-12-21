using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Visions.Queries.GetVision;

namespace Fdd.Cli.Commands;

/// <param name="Verify">The project's own build and test command, or null with --no-verify.</param>
internal sealed record LoopLimits(int MaxSessions, TimeSpan Duration, TimeSpan SessionTimeout, IReadOnlyList<string>? Verify, TimeSpan VerifyTimeout);

/// <summary>
/// `fdd agent loop`: agents work towards the approved vision until it is achieved. Each turn takes one job on a feature
/// of the vision; when no feature is open, one agent checks the vision's criteria and adds the features that are
/// missing. The code of the vision is on one branch, fdd/vis-..., and a feature joins it only when it merges and the
/// project's own tests pass there. The loop never touches the base branch: a human tests the result and merges it.
/// </summary>
/// <remarks>One job at a time, on purpose: each feature is built on, and tested with, the ones before it.</remarks>
internal sealed class AgentLoop(
    CliEnvironment env, IReadOnlyList<(IAgentQueue Queue, SessionSetup Session)> agents, SessionRunner runner,
    string baseBranch, LoopLimits limits, TimeProvider clock)
{
    private const int MaxFailuresInARow = 3;
    private const int MaxTriesOfOneJob = 3;
    private const int ReasonLines = 40;

    private readonly HashSet<Guid> _skip = [];
    private readonly Dictionary<Guid, (string Job, int Tries)> _tries = [];
    private string _branch = "";
    private int _sessions;
    private int _failures;
    private int _nextAgent;

    /// <summary>Runs until the vision is achieved (0) or something stops the loop (1).</summary>
    public async Task<int> Run(CancellationToken ct)
    {
        var (vision, problem) = await agents[0].Queue.Vision(ct);
        if (vision is null)
            return await Stop(problem ?? "there is no vision.");
        if (vision.Status == VisionStatus.Draft)
            return await Stop($"the vision \"{vision.Title}\" is a draft. A human approves it with /vision.");
        if (vision.Status == VisionStatus.Achieved)
            return await Achieved(vision);

        _branch = $"fdd/{vision.Ref.ToLowerInvariant()}";
        if (await PrepareVisionBranch() is { } branchProblem)
            return await Stop(branchProblem);
        await env.Out.WriteLineAsync(
            $"Vision {vision.Ref}: \"{vision.Title}\", {vision.Criteria.Count(c => c.IsMet)} of {vision.Criteria.Count} criteria met. The code goes to the branch {_branch}.");
        await env.Out.WriteLineAsync(
            $"Limits: {limits.MaxSessions} sessions, {limits.Duration.TotalHours:0.#} hours, {vision.MaxFeatures} features. Tests: {(limits.Verify is { } v ? string.Join(' ', v) : "none (--no-verify)")}.");
        foreach (var pause in vision.Pauses ?? [])
            await env.Out.WriteLineAsync($"The loop will wait here: {pause}.");

        // Agents build on the vision's branch: when its tests fail already, every feature would fail them too.
        if (await VerifyBase(vision.Ref, ct) is { } baseProblem)
            return await Stop(baseProblem);

        // A loop that was stopped can leave a completed feature that never joined the vision's branch.
        foreach (var done in vision.Features.Where(f => f.Status == WorkItemStatus.Completed))
        {
            if (await Join(done.Ref, verified: null, ct) is { } joinProblem)
                return await Stop($"{done.Ref} \"{done.Title}\" is complete, but does not join {_branch}. {joinProblem}");
        }

        var started = clock.GetTimestamp();
        while (true)
        {
            (vision, problem) = await agents[0].Queue.Vision(ct);
            if (vision is null)
                return await Stop(problem ?? "there is no vision.");
            if (vision.Status == VisionStatus.Achieved)
                return await Achieved(vision);
            if (vision.Status != VisionStatus.Approved)
                return await Stop("a human changed the vision, so it is a draft again. Approve it to go on.");
            if (vision.Blockers is { Count: > 0 } blockers)
                return await Stop($"the project's settings do not allow it: {string.Join("; ", blockers)}. A human changes them, for example with /setup-project.");
            if (_sessions >= limits.MaxSessions)
                return await Stop($"the limit of {limits.MaxSessions} sessions is reached (--max-sessions).");
            if (clock.GetElapsedTime(started) >= limits.Duration)
                return await Stop($"the limit of {limits.Duration.TotalHours:0.#} hours is reached (--hours).");
            if (_failures >= MaxFailuresInARow)
                return await Stop($"{MaxFailuresInARow} sessions in a row failed. Read their logs.");

            if (await NextJob(ct) is var (agent, job))
            {
                if (await DoJob(agent, job, ct) is { } jobProblem)
                    return await Stop(jobProblem);
                continue;
            }

            if (vision.Features.Where(f => f.IsOpen).ToList() is { Count: > 0 } waiting)
            {
                return await Stop("these features wait for a human: "
                    + string.Join("; ", waiting.Select(f => $"{f.Ref} \"{f.Title}\" ({f.Status})")) + ". See /session-start.");
            }
            if (await PlanRound(vision, ct) is { } roundProblem)
                return await Stop(roundProblem);
        }
    }

    // ---- One job ----

    /// <summary>
    /// The next job, for the agent after the one that worked last: then a review comes right after a build, by another
    /// agent, and one feature is finished before the next one starts.
    /// </summary>
    private async Task<(int Agent, Claimed Job)?> NextJob(CancellationToken ct)
    {
        for (var i = 0; i < agents.Count; i++)
        {
            var agent = (_nextAgent + i) % agents.Count;
            while ((await agents[agent].Queue.ClaimNext(_skip, ct, vision: true)).Job is { } job)
            {
                var tries = _tries.TryGetValue(job.WorkItemId, out var last) && last.Job == job.Job ? last.Tries + 1 : 1;
                _tries[job.WorkItemId] = (job.Job, tries);
                if (tries <= MaxTriesOfOneJob)
                    return (agent, job);

                _skip.Add(job.WorkItemId);
                await agents[agent].Queue.Comment(job.WorkItemId,
                    $"fdd agent loop: agents tried the {job.Job} job {MaxTriesOfOneJob} times and it is still not done. A human looks at it.", ct);
                await agents[agent].Queue.Release(job.WorkItemId, ct);
                await env.Out.WriteLineAsync($"{WorkItem.RefFor(job.WorkItemId)} {job.Job}: tried {MaxTriesOfOneJob} times, left for a human.");
            }
        }
        return null;
    }

    /// <summary>Does one claimed job. Returns why the loop must stop, or null to go on.</summary>
    private async Task<string?> DoJob(int agent, Claimed job, CancellationToken ct)
    {
        var (queue, session) = agents[agent];
        _nextAgent = (agent + 1) % agents.Count;
        var reference = WorkItem.RefFor(job.WorkItemId);

        // Before a feature is completed, its code must work with the features before it. A completed one cannot go back.
        string? verified = null;
        if (job.Job == WorkItem.CompleteJob)
        {
            var (commit, reason, problem) = await MergeAndVerify(reference, null, ct);
            if (problem is not null)
            {
                await queue.Release(job.WorkItemId, ct);
                return $"{reference} \"{job.Title}\": {problem}";
            }
            if (reason is not null)
            {
                await env.Out.WriteLineAsync($"{reference} complete: back to build. {reason.Split('\n')[0]}");
                await queue.Comment(job.WorkItemId, $"fdd agent loop: back to build. {reason}", ct); // the builder reads the comments
                if (await queue.ReturnToBuild(job.WorkItemId, reason, ct) is not { } refused)
                    return null;
                await queue.Release(job.WorkItemId, ct);
                return $"{reference} \"{job.Title}\" does not work on {_branch}, and it could not go back to build: {refused}";
            }
            verified = commit;
        }

        _sessions++;
        if (await runner.RunJob(job, queue, session, _branch, ct))
        {
            _failures = 0;
        }
        else
        {
            _failures++;
            await queue.Release(job.WorkItemId, ct); // else only this agent could take it again
        }

        var (vision, _) = await queue.Vision(ct);
        if (vision?.Features.FirstOrDefault(f => f.Id == job.WorkItemId) is not { Status: WorkItemStatus.Completed })
            return null;
        if (await Join(reference, verified, ct) is { } joinProblem)
            return $"{reference} \"{job.Title}\" is complete, but does not join {_branch}. {joinProblem}";
        await env.Out.WriteLineAsync($"{reference} is complete and on {_branch}.");
        return null;
    }

    // ---- The vision's branch ----

    private async Task<string?> PrepareVisionBranch()
    {
        if (!await BranchExists(_branch))
        {
            var (code, output) = await Git.Run(runner.Repository, "branch", "--no-track", _branch, baseBranch);
            return code == 0 ? null : $"the branch {_branch} could not be made from {baseBranch} ({output}).";
        }
        var (_, worktrees) = await Git.Run(runner.Repository, "worktree", "list", "--porcelain");
        return worktrees.Split('\n').Any(l => l.Trim() == $"branch refs/heads/{_branch}")
            ? $"the branch {_branch} is checked out. Switch to another branch, so the loop can add to it."
            : null;
    }

    /// <summary>
    /// Merges the vision's branch into the feature's branch and runs the project's tests on the result, in a clean
    /// checkout. Commit: the tested commit. Reason: why the feature needs more work. Problem: something the agents cannot fix.
    /// </summary>
    private async Task<(string? Commit, string? Reason, string? Problem)> MergeAndVerify(string reference, string? verified, CancellationToken ct)
    {
        var branch = SessionRunner.BranchOf(reference);
        var (worktree, problem) = await runner.EnsureWorktree(reference, _branch, ct);
        if (worktree is null)
            return (null, null, $"no worktree ({problem}).");

        var (code, output) = await Git.Run(worktree, "merge", "--no-edit", _branch);
        if (code != 0)
        {
            var (_, conflicts) = await Git.Run(worktree, "diff", "--name-only", "--diff-filter=U");
            await Git.Run(worktree, "merge", "--abort");
            return conflicts.Length == 0
                ? (null, null, $"git could not merge {_branch} into {branch} ({output}).")
                : (null, $"The code conflicts with {_branch} in: {string.Join(", ", conflicts.Split('\n').Select(f => f.Trim()))}.\n"
                    + $"Run `git merge {_branch}` on this branch, resolve the conflicts, run the tests, and commit.", null);
        }

        var commit = (await Git.Run(worktree, "rev-parse", "HEAD")).Output;
        if (limits.Verify is null || (verified is not null && await OnlyFeatureFilesChanged(verified, commit)))
            return (commit, null, null);

        await env.Out.WriteLineAsync($"{reference}: testing it with {_branch}.");
        var checkout = Path.Combine(runner.AgentsDirectory, "verify");
        if (await runner.Checkout(checkout, commit, ct) is { } checkoutProblem)
            return (null, null, checkoutProblem);
        try
        {
            var log = runner.LogPath(reference, "verify");
            var exit = await env.RunAgentSession(
                new AgentSession(limits.Verify, runner.ProjectIn(checkout), log, limits.VerifyTimeout,
                    new Dictionary<string, string> { [TeamAgentQueue.TokenVariable] = "" }), ct); // tests never need the agent's token
            if (exit == 0)
                return (commit, null, null);
            return (null, $"The tests fail on this branch together with {_branch}: `{string.Join(' ', limits.Verify)}` "
                + (exit is null ? $"did not end in {limits.VerifyTimeout.TotalMinutes:0} minutes." : $"ended with exit code {exit}.")
                + $"\nFix the code on this branch, which has {_branch} merged in. The end of the output:\n{await Tail(log, ct)}", null);
        }
        catch (FileNotFoundException e)
        {
            return (null, null, $"the test command could not start: {e.Message.Replace("--command", "--verify", StringComparison.Ordinal)}");
        }
        finally
        {
            await runner.RemoveCheckout(checkout);
        }
    }

    /// <summary>Puts a completed feature on the vision's branch. Returns why it cannot, or null.</summary>
    /// <summary>Runs --verify on the vision's branch as it is. Returns why the loop must not start, or null.</summary>
    private async Task<string?> VerifyBase(string reference, CancellationToken ct)
    {
        if (limits.Verify is null)
            return null;
        await env.Out.WriteLineAsync($"Testing {_branch} before the agents start.");
        var commit = (await Git.Run(runner.Repository, "rev-parse", _branch)).Output;
        var checkout = Path.Combine(runner.AgentsDirectory, "verify");
        if (await runner.Checkout(checkout, commit, ct) is { } checkoutProblem)
            return checkoutProblem;
        try
        {
            var log = runner.LogPath(reference, "verify");
            var exit = await env.RunAgentSession(
                new AgentSession(limits.Verify, runner.ProjectIn(checkout), log, limits.VerifyTimeout,
                    new Dictionary<string, string> { [TeamAgentQueue.TokenVariable] = "" }), ct);
            return exit == 0 ? null
                : $"the tests fail on {_branch} before any agent works: `{string.Join(' ', limits.Verify)}` "
                    + (exit is null ? $"did not end in {limits.VerifyTimeout.TotalMinutes:0} minutes." : $"ended with exit code {exit}.")
                    + $" Fix the base first, so that each feature is tested on code that works. Log: {log}";
        }
        catch (FileNotFoundException e)
        {
            return $"the test command could not start: {e.Message.Replace("--command", "--verify", StringComparison.Ordinal)}";
        }
        finally
        {
            await runner.RemoveCheckout(checkout);
        }
    }

    private async Task<string?> Join(string reference, string? verified, CancellationToken ct)
    {
        var branch = SessionRunner.BranchOf(reference);
        if (!await BranchExists(branch))
            return null; // it joined before, or its jobs changed no file
        var (_, reason, problem) = await MergeAndVerify(reference, verified, ct);
        if ((problem ?? reason) is { } why)
            return why;
        // The feature's branch contains the vision's branch, so this only moves the vision's branch forward.
        var (code, output) = await Git.Run(runner.Repository, "fetch", ".", $"{branch}:{_branch}");
        if (code != 0)
            return $"git could not move {_branch} forward ({output}).";
        await runner.CleanUp(reference, _branch, agents[0].Session.Ignored, ct);
        return null;
    }

    private async Task<bool> BranchExists(string branch) =>
        (await Git.Run(runner.Repository, "rev-parse", "--verify", "--quiet", $"refs/heads/{branch}")).ExitCode == 0;

    /// <summary>Completing a feature removes its feature file. That alone needs no second test run.</summary>
    private async Task<bool> OnlyFeatureFilesChanged(string from, string to)
    {
        var (code, files) = await Git.Run(runner.Repository, "diff", "--name-only", from, to);
        return code == 0 && files.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .All(f => f.Contains("docs/features/", StringComparison.Ordinal) && f.EndsWith(".md", StringComparison.Ordinal));
    }

    private static async Task<string> Tail(string log, CancellationToken ct) =>
        File.Exists(log) ? string.Join('\n', (await File.ReadAllLinesAsync(log, ct)).TakeLast(ReasonLines)) : "(no output)";

    // ---- A round: check the vision, then plan ----

    /// <summary>One agent checks the criteria on the vision's branch and adds the features that are missing.</summary>
    private async Task<string?> PlanRound(VisionView before, CancellationToken ct)
    {
        string? refused = null;
        for (var agent = 0; agent < agents.Count; agent++)
        {
            var (queue, session) = agents[agent];
            if (await queue.StartVisionRound(ct) is { } refusal)
            {
                refused ??= refusal;
                continue;
            }

            await env.Out.WriteLineAsync($"Round {before.Rounds + 1}: {queue.AgentName} checks the vision and plans.");
            _sessions++;
            _nextAgent = 0;
            if (!await runner.RunVisionRound(before.Ref, queue, session, _branch, ct))
            {
                _failures++;
                return null; // the same agent may start the round again
            }
            _failures = 0;

            var (after, _) = await queue.Vision(ct);
            if (after is null || after.Status != VisionStatus.Approved || after.Features.Count > before.Features.Count)
                return null;
            return "the round added no features, and these criteria are not met:"
                + string.Concat(after.Criteria.Where(c => !c.IsMet).Select(c => $"\n  {c.Number}. {c.Text} ({c.Evidence ?? "not checked"})"));
        }
        return $"no agent can plan the vision: {refused} Planning needs the role senior-developer.";
    }

    // ---- The end ----

    private async Task<int> Achieved(VisionView vision)
    {
        await env.Out.WriteLineAsync($"The vision \"{vision.Title}\" is achieved, after {_sessions} session(s) in this run:");
        foreach (var criterion in vision.Criteria)
            await env.Out.WriteLineAsync($"  {criterion.Number}. {criterion.Text}: {criterion.Evidence}");
        await env.Out.WriteLineAsync($"Test the branch fdd/{vision.Ref.ToLowerInvariant()} yourself, then merge it into {baseBranch}.");
        return 0;
    }

    private async Task<int> Stop(string reason)
    {
        await env.Out.WriteLineAsync($"Stopped after {_sessions} session(s): {reason}");
        if (_branch.Length > 0)
            await env.Out.WriteLineAsync($"Run the same command again to go on. The code so far is on {_branch}.");
        return 1;
    }
}
