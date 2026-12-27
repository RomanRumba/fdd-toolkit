using Fdd.Core.Domain.WorkItems;

namespace Fdd.Cli.Commands;

/// <param name="Checks">The commands that must pass before code is merged: build and tests, then the style tools. Empty with --no-verify.</param>
/// <param name="MergeToBase">Finished work goes back to the base branch (git.feature-branches). False: a human merges.</param>
/// <param name="BaseGiven">The user named the base branch on the command line.</param>
internal sealed record LoopLimits(
    int MaxSessions, TimeSpan Duration, TimeSpan SessionTimeout, IReadOnlyList<IReadOnlyList<string>> Checks, TimeSpan VerifyTimeout,
    bool MergeToBase, bool BaseGiven);

/// <summary>
/// What `fdd agent loop` (a vision) and `fdd agent hand-off` (approved features) share: agents take one job after
/// another, and the code of finished features is on one shared branch. Code is merged in one way only: the runner makes
/// the merge commit in a checkout of its own, runs the project's checks on it, and only then moves the branch to it.
/// </summary>
/// <remarks>One job at a time, on purpose: each feature is built on, and tested with, the ones before it.</remarks>
/// <param name="name">The command, for the comments that the agents and the humans read.</param>
/// <param name="prompt">The prompt of a session, or null for the agent's usual one.</param>
internal abstract class BranchLoop(
    string name, CliEnvironment env, IReadOnlyList<(IAgentQueue Queue, SessionSetup Session)> agents, SessionRunner runner,
    string baseBranch, LoopLimits limits, string? prompt = null)
{
    protected const int MaxFailuresInARow = 3;
    protected CliEnvironment Env => env;
    protected IReadOnlyList<(IAgentQueue Queue, SessionSetup Session)> Agents => agents;
    protected SessionRunner Runner => runner;
    protected LoopLimits Limits => limits;

    private const int MaxTriesOfOneJob = 3;
    private const int ReasonLines = 40;

    /// <summary>The git setting of the shared branch that says from which branch it was made.</summary>
    private const string BaseMark = "fddbase";

    protected readonly HashSet<Guid> _skip = [];
    protected readonly Dictionary<Guid, (string Job, int Tries)> _tries = [];
    protected string _base = baseBranch;
    protected string _branch = "";
    protected int _sessions;
    protected int _failures;
    protected int _nextAgent;

    /// <summary>The file trees whose checks passed in this run: another commit with the same files needs no second run.</summary>
    private readonly HashSet<string> _checked = [];
    private (string Base, string Branch, string Problem, TimeSpan At)? _notFollowed;

    /// <summary>The commit of the base branch that the shared branch got last, on the shared branch; and commits that somebody took out of the base branch.</summary>
    private const string FollowedMark = "fddfollowed";
    private const string RemovedKey = "fdd.removed";

    /// <summary>The commit of a feature's branch that the reviewers saw.</summary>
    private const string ReviewedMark = "fddreviewed";

    /// <summary>A check can fail for a reason outside the code (a port, the network), so a failed one is tried again after this time.</summary>
    protected static readonly TimeSpan TryAgainAfter = TimeSpan.FromMinutes(15);

    /// <summary>How long this run waited. Work between two waits changes commits, so it needs no clock.</summary>
    protected TimeSpan Waited { get; private set; }

    protected async Task Wait(TimeSpan time, CancellationToken ct)
    {
        await env.Wait(time, ct);
        Waited += time;
    }

    /// <summary>Claims the next job of this loop for one agent, or null.</summary>
    protected abstract Task<Claimed?> Claim(IAgentQueue queue, IReadOnlySet<Guid> skip, CancellationToken ct);

    /// <summary>Whether the feature is completed after a session on it.</summary>
    protected abstract Task<bool> IsCompleted(IAgentQueue queue, Claimed job, CancellationToken ct);

    /// <summary>
    /// Makes the feature's branch ready for the job. Go: do the job. Problem: why the loop must stop. Neither: the loop
    /// goes on with another job.
    /// </summary>
    protected virtual Task<(bool Go, string? Problem)> PrepareFeature(IAgentQueue queue, Claimed job, string reference, CancellationToken ct) =>
        Task.FromResult<(bool, string?)>((true, null));

    /// <summary>The branch that a finished feature must work with, before it is completed.</summary>
    protected virtual string Target => _branch;

    /// <summary>A feature's branch is removed when this branch holds all of it. Null: never.</summary>
    protected virtual string? RemoveWhenIn => _branch;

    /// <summary>Agents tried a job too often: a human looks at it.</summary>
    protected virtual async Task GiveUp(IAgentQueue queue, Claimed job, string reason, CancellationToken ct)
    {
        _skip.Add(job.WorkItemId);
        await queue.Comment(job.WorkItemId, $"{name}: {reason} A human looks at it.", ct);
        await queue.Release(job.WorkItemId, ct);
    }

    protected virtual Task SessionFailed(IAgentQueue queue, Claimed job, string? log, CancellationToken ct) => Task.CompletedTask;

    protected virtual void SessionPassed(Claimed job) { }

    /// <summary>Whether the job is done, or waits for somebody. A session can end well and have done nothing.</summary>
    protected virtual Task<bool> MadeProgress(IAgentQueue queue, Claimed job, CancellationToken ct) => Task.FromResult(true);

    // ---- One job ----

    /// <summary>
    /// The next job, for the agent after the one that worked last: then a review comes right after a build, by another
    /// agent, and one feature is finished before the next one starts.
    /// </summary>
    protected async Task<(int Agent, Claimed Job)?> NextJob(IReadOnlySet<Guid> skip, CancellationToken ct)
    {
        for (var i = 0; i < agents.Count; i++)
        {
            var agent = (_nextAgent + i) % agents.Count;
            while (await Claim(agents[agent].Queue, _skip.Union(skip).ToHashSet(), ct) is { } job)
            {
                var tries = _tries.TryGetValue(job.WorkItemId, out var last) && last.Job == job.Job ? last.Tries + 1 : 1;
                _tries[job.WorkItemId] = (job.Job, tries);
                if (tries <= MaxTriesOfOneJob)
                    return (agent, job);

                _tries.Remove(job.WorkItemId);
                await GiveUp(agents[agent].Queue, job, $"agents tried the {job.Job} job {MaxTriesOfOneJob} times and it is still not done.", ct);
                await env.Out.WriteLineAsync($"{WorkItem.RefFor(job.WorkItemId)} {job.Job}: tried {MaxTriesOfOneJob} times, left for a human.");
            }
        }
        return null;
    }

    /// <summary>Does one claimed job. Returns why the loop must stop, or null to go on.</summary>
    protected async Task<string?> DoJob(int agent, Claimed job, CancellationToken ct)
    {
        var (queue, session) = agents[agent];
        _nextAgent = (agent + 1) % agents.Count;
        var reference = WorkItem.RefFor(job.WorkItemId);
        var (go, notReady) = await PrepareFeature(queue, job, reference, ct);
        if (!go)
        {
            if (notReady is not null)
                await queue.Release(job.WorkItemId, ct);
            return notReady;
        }

        // Before a feature is completed, its code must work with the code it joins. A completed one cannot go back.
        Merged? tested = null;
        var branch = SessionRunner.BranchOf(reference);
        if (WorkItem.IsPanelJob(job.Job) && await BranchExists(branch))
            await MarkReviewed(branch);
        if (job.Job == WorkItem.CompleteJob && await BranchExists(branch))
        {
            if (await NotReviewed(branch) is { } unseen)
                return await BackToBuild(queue, job.WorkItemId, reference, job.Title, Target, unseen, ct);
            tested = await MergeAndCheck(Target, SessionRunner.BranchOf(reference), $"Merge {reference}: {job.Title}", reference, null, ct);
            if (tested.Problem is { } problem)
            {
                await queue.Release(job.WorkItemId, ct);
                return $"{reference} \"{job.Title}\": {problem}";
            }
            if (tested.Reason is { } reason)
                return await BackToBuild(queue, job.WorkItemId, reference, job.Title, Target, reason, ct);
        }

        _sessions++;
        var (ok, log) = await runner.RunJob(job, queue, session, _branch, ct, prompt, RemoveWhenIn);
        if (ok && job.Job == WorkItem.BuildJob && await BranchExists(branch))
            await MarkReviewed(branch);
        if (ok && await MadeProgress(queue, job, ct))
        {
            _failures = 0;
            SessionPassed(job);
        }
        else
        {
            _failures++;
            await queue.Release(job.WorkItemId, ct); // else only this agent could take it again
            await SessionFailed(queue, job, log, ct);
        }

        return await IsCompleted(queue, job, ct) ? await Finish(reference, job.Title, tested, ct) : null;
    }

    private async Task MarkReviewed(string branch) =>
        await Git.Run(runner.Repository, "config", $"branch.{branch}.{ReviewedMark}", await Sha(branch));

    /// <summary>Why the branch holds code that the reviewers did not see, or null. Without a mark, a human built it.</summary>
    protected async Task<string?> NotReviewed(string branch)
    {
        var (code, reviewed) = await Git.Run(runner.Repository, "config", "--get", $"branch.{branch}.{ReviewedMark}");
        if (code != 0 || await OnlyFeatureFilesChanged(reviewed, branch))
            return null;
        return $"The branch {branch} changed after its review, so nobody checked the last commits: git diff {reviewed[..10]} {branch}. Check them, and submit the code for review again.";
    }

    /// <summary>Sends built code back to build. Returns why the loop must stop, or null.</summary>
    protected async Task<string?> BackToBuild(IAgentQueue queue, Guid id, string reference, string title, string into, string reason, CancellationToken ct)
    {
        await env.Out.WriteLineAsync($"{reference} \"{title}\": back to build. {reason.Split('\n')[0]}");
        await queue.Comment(id, $"{name}: back to build. {reason}", ct); // the builder reads the comments
        if (await queue.ReturnToBuild(id, reason, ct) is not { } refused)
            return null;
        await queue.Release(id, ct);
        return $"{reference} \"{title}\" does not work on {into}, and it could not go back to build: {refused}";
    }

    /// <summary>Puts a completed feature where it belongs. Returns why the loop must stop, or null.</summary>
    protected virtual async Task<string?> Finish(string reference, string title, Merged? tested, CancellationToken ct)
    {
        if (await Join(reference, title, tested, ct) is { } problem)
            return $"{reference} \"{title}\" is complete, but does not join {_branch}. {problem}";
        await env.Out.WriteLineAsync($"{reference} is complete and on {_branch}.");
        return null;
    }

    /// <summary>Puts a completed feature on the shared branch. Returns why it cannot, or null.</summary>
    protected async Task<string?> Join(string reference, string title, Merged? tested, CancellationToken ct)
    {
        var branch = SessionRunner.BranchOf(reference);
        if (!await BranchExists(branch))
            return null; // it joined before, or its jobs changed no file
        var merged = await MergeAndCheck(_branch, branch, $"Merge {reference}: {title}", reference, tested, ct);
        if ((merged.Problem ?? merged.Reason) is { } why)
            return why;
        if (await Move(_branch, merged.Commit!, merged.Into) is { } problem)
            return problem;
        await runner.CleanUp(reference, RemoveWhenIn, agents[0].Session.Ignored, ct);
        return null;
    }

    // ---- Merge ----

    /// <param name="Into">The commit of the branch that the code was merged into.</param>
    /// <param name="From">The commit that was merged.</param>
    /// <param name="Commit">The merge commit whose checks passed.</param>
    /// <param name="Reason">Why the code needs more work: a conflict, or checks that fail.</param>
    /// <param name="Problem">Something that agents cannot fix.</param>
    protected sealed record Merged(string Into, string From, string? Commit = null, string? Reason = null, string? Problem = null);

    /// <summary>
    /// Merges one branch into another in a checkout of its own, and runs the checks on the result. No branch moves: see
    /// <see cref="Move"/>. With <paramref name="tested"/>, a result that differs only in feature files is not tested again.
    /// </summary>
    protected async Task<Merged> MergeAndCheck(string into, string from, string message, string reference, Merged? tested, CancellationToken ct)
    {
        var result = new Merged(await Sha(into), await Sha(from));
        if (result.Into.Length == 0 || result.From.Length == 0)
            return result with { Problem = $"there is no branch {(result.Into.Length == 0 ? into : from)}." };
        var (checkout, checkoutProblem) = await runner.Checkout("verify", result.Into, ct);
        if (checkout is null)
            return result with { Problem = checkoutProblem };
        try
        {
            var (code, output) = await Git.Run(checkout, "-c", $"core.hooksPath={runner.NoHooks}", "merge", "--no-ff", "--no-edit", "-m", message, result.From);
            if (code != 0)
            {
                var (_, conflicts) = await Git.Run(checkout, "diff", "--name-only", "--diff-filter=U");
                return conflicts.Length == 0
                    ? result with { Problem = $"git could not merge {from} into {into} ({output})." }
                    : result with
                    {
                        Reason = $"The code conflicts with {into} in: {string.Join(", ", Lines(conflicts))}.\n"
                            + $"Run `git merge {into}` on the branch {from}, resolve the conflicts, run the tests, and commit.",
                    };
            }
            var commit = await Sha("HEAD", checkout);
            var known = tested is { Commit: not null } && tested.Into == result.Into && await OnlyFeatureFilesChanged(tested.From, result.From);
            if (!known && await FailedCheck(checkout, $"{reference}: testing it with {into}.", reference, ct) is var (failure, problem) && (failure ?? problem) is not null)
            {
                return problem is not null ? result with { Problem = problem }
                    : result with { Reason = $"The checks fail on {from} together with {into}: {failure}\nRun `git merge {into}` on the branch {from}, then fix the code there." };
            }
            _checked.Add(await Tree(commit));
            return result with { Commit = commit };
        }
        finally
        {
            await runner.RemoveCheckout(checkout);
        }
    }

    /// <summary>Runs the checks in a checkout. Failure: which one failed, with the end of its output. Problem: it could not start.</summary>
    private async Task<(string? Failure, string? Problem)> FailedCheck(string checkout, string what, string reference, CancellationToken ct)
    {
        if (limits.Checks.Count == 0 || _checked.Contains(await Tree("HEAD", checkout)))
            return (null, null);
        await env.Out.WriteLineAsync(what);
        foreach (var check in limits.Checks)
        {
            var log = runner.LogPath(reference, "verify");
            try
            {
                var exit = await env.RunAgentSession(
                    new AgentSession(check, runner.ProjectIn(checkout), log, limits.VerifyTimeout,
                        new Dictionary<string, string> { [TeamAgentQueue.TokenVariable] = "" }), ct); // checks never need the agent's token
                if (exit != 0)
                {
                    return ($"`{string.Join(' ', check)}` "
                        + (exit is null ? $"did not end in {limits.VerifyTimeout.TotalMinutes:0} minutes." : $"ended with exit code {exit}.")
                        + $" The end of the output:\n{await Tail(log, ct)}\nLog: {log}", null);
                }
            }
            catch (FileNotFoundException e)
            {
                return (null, $"the check could not start: {e.Message.Replace("--command", "--verify", StringComparison.Ordinal)}");
            }
        }
        return (null, null);
    }

    /// <summary>
    /// Moves a branch forward to a commit that contains it. When the branch is open in a folder, git updates the files
    /// there, and nothing happens while somebody has changes in that folder. Returns why it did not move, or null.
    /// </summary>
    protected async Task<string?> Move(string branch, string commit, string old)
    {
        if (commit == old)
            return null;
        if (await Busy(branch) is { } busy)
            return busy;
        var (code, output) = await FolderOf(branch) is { } folder
            ? await Sha(branch) != old ? (1, "it moved meanwhile") : await Git.Run(folder, "merge", "--ff-only", commit)
            : await Git.Run(runner.Repository, "update-ref", $"refs/heads/{branch}", commit, old);
        return code == 0 ? null : $"git could not move {branch} forward ({output}).";
    }

    /// <summary>Why a branch that is open in a folder cannot move now, or null.</summary>
    protected async Task<string?> Busy(string branch) =>
        await FolderOf(branch) is { } folder && (await Git.Run(folder, "status", "--porcelain", "--untracked-files=no")).Output.Length > 0
            ? $"{branch} is open in {folder} with changes that are not committed. Commit them, or put them away with git stash." : null;

    /// <summary>The folder where the branch is checked out, or null.</summary>
    protected async Task<string?> FolderOf(string branch)
    {
        var (_, worktrees) = await Git.Run(runner.Repository, "worktree", "list", "--porcelain");
        string? folder = null;
        foreach (var line in Lines(worktrees))
        {
            if (line.StartsWith("worktree ", StringComparison.Ordinal))
                folder = line["worktree ".Length..];
            else if (line == $"branch refs/heads/{branch}")
                return folder;
        }
        return null;
    }

    // ---- The shared branch and its base ----

    /// <summary>
    /// The base is the one that the shared branch was made from, whatever is checked out now: else a start on another
    /// branch would bring that branch's code into it. Returns a problem, or null.
    /// </summary>
    protected async Task<string?> UseBase()
    {
        var (code, saved) = await Git.Run(runner.Repository, "config", "--get", $"branch.{_branch}.{BaseMark}");
        if (await BranchExists(_branch) && code == 0 && saved.Length > 0 && saved != _base)
        {
            if (limits.BaseGiven)
                return $"{_branch} was made from {saved}, not from {_base}. Merge it and delete it first, or leave out --base.";
            await env.Out.WriteLineAsync($"{_branch} was made from {saved}, so that stays the base, not {_base}.");
            _base = saved;
        }
        if (await Sha(_base) is "")
            return $"there is no branch {_base}. Name the main branch with --base, or in the setting git.main-branch.";
        return limits.MergeToBase && !await BranchExists(_base)
            ? $"{_base} is not a local branch, so finished work cannot be merged into it. Name a local branch with --base." : null;
    }

    protected async Task<string?> PrepareBranch()
    {
        if (!await BranchExists(_branch))
        {
            var (code, output) = await Git.Run(runner.Repository, "branch", "--no-track", _branch, _base);
            if (code != 0)
                return $"the branch {_branch} could not be made from {_base} ({output}).";
        }
        await Mark(BaseMark, _base);
        return await FolderOf(_branch) is not null ? $"the branch {_branch} is checked out. Switch to another branch, so the program can add to it." : null;
    }

    /// <summary>
    /// Brings new commits of the base branch to the shared branch, after the checks passed on the result: work of
    /// humans, and merges of finished features. Returns why it cannot, or null.
    /// </summary>
    protected async Task<string?> FollowBase(CancellationToken ct)
    {
        var (from, to) = (await Sha(_base), await Sha(_branch));
        if (await RemovedFromBase(from, ct) is { } removed)
            return removed;
        if (await IsAncestor(_base, _branch))
        {
            await Followed(from);
            return null;
        }
        if (_notFollowed is { } last && last.Base == from && last.Branch == to && Waited - last.At < TryAgainAfter)
            return last.Problem; // nothing changed since the last look

        string? problem;
        string? next;
        if (await IsAncestor(_branch, _base))
        {
            next = from;
            problem = await CheckFailure(from, _base, ct);
        }
        else
        {
            // The base is the first parent, so its own history stays the main line when it takes this commit later.
            var merged = await MergeAndCheck(_base, _branch, $"Merge {_branch}", "base", null, ct);
            // Everything on the shared branch is on the base branch already: it starts again from there.
            next = merged.Commit is { } commit && await Tree(commit) == await Tree(from) ? from : merged.Commit;
            problem = merged.Problem ?? (merged.Reason is not { } reason ? null
                : reason.StartsWith("The code conflicts", StringComparison.Ordinal)
                    ? $"{_base} conflicts with {_branch} in: {reason.Split('\n')[0].Split(" in: ")[1]} Merge {_base} into {_branch} yourself, commit, and switch back to {_base}."
                    : $"the checks fail on {_base} together with {_branch}. {reason}");
        }
        problem ??= await Move(_branch, next!, to);
        _notFollowed = problem is null ? null : (from, to, problem, Waited);
        if (problem is null)
            await Followed(from);
        return problem;
    }

    private async Task Followed(string commit) => await Mark(FollowedMark, commit);

    /// <summary>Saves a git setting of the shared branch, when it is not that already.</summary>
    private async Task Mark(string name, string value)
    {
        var key = $"branch.{_branch}.{name}";
        if ((await Git.Run(runner.Repository, "config", "--get", key)).Output != value)
            await Git.Run(runner.Repository, "config", key, value);
    }

    /// <summary>
    /// Somebody took commits out of the base branch (reset, amend, rebase), but the shared branch still has them: the next merge
    /// would bring them back. When the shared branch has nothing else, it starts again from the base branch. Else a human decides.
    /// </summary>
    private async Task<string?> RemovedFromBase(string now, CancellationToken ct)
    {
        var (code, followed) = await Git.Run(runner.Repository, "config", "--get", $"branch.{_branch}.{FollowedMark}");
        if (code != 0 || await Sha(followed) is "" || await IsAncestor(followed, _base))
            return null;
        if (!(await Values(RemovedKey)).Contains(followed))
            await Git.Run(runner.Repository, "config", "--add", RemovedKey, followed);
        if (!await IsAncestor(_branch, followed))
        {
            return $"commits were taken out of {_base} (it was at {followed[..10]}), and {_branch} still has them, so they would come back. "
                + $"Put them back, or delete the shared branch: git branch -D {_branch}. It is made again from {_base}, with the features that wait for approval";
        }
        if (await CheckFailure(now, _base, ct) is { } failure)
            return failure;
        if (await Move(_branch, now, await Sha(_branch)) is { } notMoved)
            return notMoved;
        await env.Out.WriteLineAsync($"Commits were taken out of {_base}, so {_branch} starts again from it.");
        await Followed(now);
        return null;
    }

    /// <summary>Why the branch would bring back commits that somebody took out of the base branch, or null.</summary>
    protected async Task<string?> BringsBackRemoved(string branch)
    {
        foreach (var removed in await Values(RemovedKey))
        {
            var gone = Lines((await Git.Run(runner.Repository, "rev-list", $"{_base}..{removed}")).Output).ToHashSet();
            var (code, commits) = await Git.Run(runner.Repository, "rev-list", $"{_base}..{branch}");
            if (code == 0 && Lines(commits).FirstOrDefault(gone.Contains) is { } back)
                return $"{branch} holds the commit {back[..10]}, which somebody took out of {_base}. A human merges it, without that commit";
        }
        return null;
    }

    protected async Task<List<string>> Values(string key) =>
        await Git.Run(runner.Repository, "config", "--get-all", key) is (0, var values) ? Lines(values) : [];

    /// <summary>Runs the checks on the shared branch as it is, before agents work. Returns why the loop must not start, or null.</summary>
    protected async Task<string?> VerifyBranch(CancellationToken ct) => await CheckFailure(await Sha(_branch), _branch, ct);

    private async Task<string?> CheckFailure(string commit, string branch, CancellationToken ct)
    {
        if (limits.Checks.Count == 0 || _checked.Contains(await Tree(commit)))
            return null;
        var (checkout, checkoutProblem) = await runner.Checkout("verify", commit, ct);
        if (checkout is null)
            return checkoutProblem;
        try
        {
            var (failure, problem) = await FailedCheck(checkout, $"Testing {branch} before the agents go on.", "base", ct);
            if (failure is not null)
                return $"the checks fail on {branch} before any agent works: {failure}\nFix {_base} first, so that each feature is tested on code that works.";
            if (problem is null)
                _checked.Add(await Tree(commit));
            return problem;
        }
        finally
        {
            await runner.RemoveCheckout(checkout);
        }
    }

    // ---- Small helpers ----

    protected async Task<string> Sha(string commit, string? folder = null) =>
        await Git.Run(folder ?? runner.Repository, "rev-parse", "--verify", "--quiet", $"{commit}^{{commit}}") is (0, var sha) ? sha : "";

    private async Task<string> Tree(string commit, string? folder = null) =>
        (await Git.Run(folder ?? runner.Repository, "rev-parse", $"{commit}^{{tree}}")).Output;

    protected async Task<bool> IsAncestor(string older, string newer) =>
        (await Git.Run(runner.Repository, "merge-base", "--is-ancestor", older, newer)).ExitCode == 0;

    protected async Task<bool> BranchExists(string branch) =>
        (await Git.Run(runner.Repository, "rev-parse", "--verify", "--quiet", $"refs/heads/{branch}")).ExitCode == 0;

    protected static List<string> Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>Completing a feature removes its feature file. That alone needs no second test run.</summary>
    private async Task<bool> OnlyFeatureFilesChanged(string from, string to)
    {
        var (code, files) = await Git.Run(runner.Repository, "diff", "--name-only", from, to);
        return code == 0 && Lines(files).All(f => f.Contains("docs/features/", StringComparison.Ordinal) && f.EndsWith(".md", StringComparison.Ordinal));
    }

    private static async Task<string> Tail(string log, CancellationToken ct) =>
        File.Exists(log) ? string.Join('\n', (await File.ReadAllLinesAsync(log, ct)).TakeLast(ReasonLines)) : "(no output)";

    // ---- The end ----

    protected async Task<int> Stop(string reason)
    {
        await env.Out.WriteLineAsync($"Stopped after {_sessions} session(s): {reason}");
        if (_branch.Length > 0)
            await env.Out.WriteLineAsync($"Run the same command again to go on. The code so far is on {_branch}.");
        return 1;
    }
}
