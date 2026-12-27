using System.Text.RegularExpressions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.HandOff.Queries.GetHandOff;

namespace Fdd.Cli.Commands;

/// <param name="Feature">The one feature to finish (an id or a ref), or null for all approved features.</param>
/// <param name="Once">Stop when no feature is ready, instead of waiting for the next one.</param>
/// <param name="AllowMissingCode">Start a feature also when no commit of the features it needs is in this repository.</param>
/// <param name="Give">Gives a feature to agents as the user who runs the program (local mode); returns why not, or null.</param>
internal sealed record HandOffOptions(
    string? Feature, bool Once, TimeSpan Poll, bool AllowMissingCode = false, Func<Guid, CancellationToken, Task<string?>>? Give = null);

/// <summary>
/// `fdd agent hand-off`: agents take the approved features one after another and finish each one, from the stage where
/// it is now. Without a named feature it goes on until the user stops it, and waits when nothing is ready. A feature
/// that needs a human is left, and does not stop the others.
/// Each feature has its own branch, made from the shared branch fdd/hand-off. A finished feature is merged into the base
/// branch. While features wait for a human's approval, their code is on the shared branch, so the next ones can use it.
/// </summary>
internal sealed partial class HandOffLoop(
    CliEnvironment env, IReadOnlyList<(IAgentQueue Queue, SessionSetup Session)> agents, SessionRunner runner,
    string baseBranch, LoopLimits limits, HandOffOptions options, TimeProvider clock)
    : BranchLoop("fdd agent hand-off", env, agents, runner, baseBranch, limits, runner.Profile.HandOffPrompt)
{
    public const string Branch = "fdd/hand-off";
    public const string ReportFile = "hand-off-report.md";

    /// <summary>The git settings of a feature's branch: its work item, until its code is where it belongs; and that it is on the shared branch.</summary>
    private const string BranchMark = "fddhandoff";
    private const string SharedMark = "fddshared";

    /// <summary>
    /// The features that joined the shared branch: "work item id, last commit of the feature, merge commit". From this, and
    /// not from commit messages, the program knows which features a branch holds. /build reads it too.
    /// </summary>
    private const string JoinedKey = "fdd.joined";

    private const int MaxFailuresOfOneFeature = 2;
    private const int MaxPausesWithoutSuccess = 6;
    private const int MaxLimitPauses = 48; // half a day
    private static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(15);

    private readonly HashSet<string> _told = [];
    private readonly Dictionary<Guid, int> _failed = [];
    private readonly HashSet<Guid> _failedInARow = [];
    private readonly Dictionary<string, int> _sessionsOf = [];
    /// <summary>Why a finished feature is not on the base branch.</summary>
    private readonly Dictionary<string, string> _notMerged = [];
    /// <summary>Merges whose code conflicted or failed a check, and when: the same two commits are tried again only after a while.</summary>
    private readonly Dictionary<(string Into, string From), TimeSpan> _failedMerges = [];
    /// <summary>Pauses for a limit after a session on the feature. While sessions of others work, the text in its log is not a limit.</summary>
    private readonly Dictionary<Guid, int> _limits = [];
    private readonly HashSet<Guid> _noLimit = [];
    private Guid? _named;
    private Guid? _tryOthersFirst;
    private int _pauses;
    private TimeSpan? _pause;
    private (IAgentQueue Queue, Claimed Job)? _current;

    protected override string Target => Limits.MergeToBase ? _base : _branch;
    protected override string? RemoveWhenIn => Limits.MergeToBase ? _base : null;

    /// <summary>Exit code 0: the named feature is done as far as agents can, nothing is left (--once), or the user stopped it. 1: something stopped it.</summary>
    public async Task<int> Run(CancellationToken ct)
    {
        try
        {
            return await Work(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Released, so that anyone can go on with it. Its code so far is in its worktree and on its branch.
            try
            {
                if (_current is var (queue, job))
                    await queue.Release(job.WorkItemId, CancellationToken.None);
            }
            catch (QueueUnavailableException)
            {
                // The claim ends by itself.
            }
            await Env.Out.WriteLineAsync($"Stopped by you after {_sessions} session(s). Run the same command again to go on.");
            return 0;
        }
        catch (QueueUnavailableException e)
        {
            return await Stop(e.Message); // at the start: wrong server or no network. Later, the loop waits.
        }
    }

    private async Task<int> Work(CancellationToken ct)
    {
        var (view, problem) = await Agents[0].Queue.HandOff(options.Feature, ct);
        if (view is null)
            return await Stop(problem ?? "the features could not be read.");
        if (Blocked(view) is { } blocked)
            return await Stop(blocked);
        var named = options.Feature is null ? null : view.Features.Single();
        _named = named?.Id;
        if (named?.State == HandOffState.NotApproved)
            return await Stop($"{Name(named)}: {named.Reason}.");
        if (named is { State: HandOffState.WaitsForHuman or HandOffState.WaitsForFeature or HandOffState.AtWork }
            && options.Give is not null && await options.Give(named.Id, ct) is { } notGiven)
            return await Stop($"{Name(named)}: {notGiven}");

        _branch = Branch;
        if ((await UseBase() ?? await PrepareBranch()) is { } branchProblem)
            return await Stop(branchProblem);
        await Env.Out.WriteLineAsync((named is null ? "Approved features, one after another, until you stop it (Ctrl+C)." : $"Only {Name(named)}.")
            + (Limits.MergeToBase
                ? $" A finished feature is merged into {_base}" + (view.Settings.AgentsComplete ? " when all checks pass." : " after you approve it.")
                : $" The code goes to {_branch}. You merge it into {_base}.")
            + " Nothing is pushed.");
        await Env.Out.WriteLineAsync(
            $"Limits: {(Limits.MaxSessions == int.MaxValue ? "no limit of sessions" : $"{Limits.MaxSessions} sessions")}, "
            + $"{(Limits.Duration == TimeSpan.MaxValue ? "no limit of hours" : $"{Limits.Duration.TotalHours:0.#} hours")}. "
            + $"Checks: {(Limits.Checks.Count > 0 ? string.Join("; ", Limits.Checks.Select(c => string.Join(' ', c))) : "none (--no-verify)")}.");
        foreach (var pause in view.Pauses)
            await Env.Out.WriteLineAsync($"A feature can wait here: {pause}.");
        if ((await FollowBase(ct) ?? await VerifyBranch(ct)) is { } baseProblem)
            return await Stop(baseProblem);

        var started = clock.GetTimestamp();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            int? exit;
            try
            {
                exit = await Turn(started, ct);
            }
            catch (QueueUnavailableException e)
            {
                // The job stays claimed by the agent, who gets it first when the server answers again.
                _current = null;
                if (_told.Add("server"))
                    await Env.Out.WriteLineAsync($"{e.Message} Waiting for it.");
                await Wait(options.Poll, ct);
                continue;
            }
            if (exit is { } code)
                return code;
            _told.Remove("server");
        }
    }

    /// <summary>One look and at most one job. Returns the exit code when the run ends.</summary>
    private async Task<int?> Turn(long started, CancellationToken ct)
    {
        var (view, problem) = await Agents[0].Queue.HandOff(_named?.ToString(), ct);
        if (view is null)
            return await Stop(problem ?? "the features could not be read.");
        if (Blocked(view) is { } blocked)
            return await Stop(blocked);
        if (clock.GetElapsedTime(started) >= Limits.Duration)
            return await Stop($"the limit of {Limits.Duration.TotalHours:0.#} hours is reached (--hours).");
        if (_pause is { } pause)
        {
            _pause = null;
            await Wait(pause, ct);
            return null;
        }
        if (_pauses > MaxPausesWithoutSuccess)
            return await Stop($"sessions still fail after {MaxPausesWithoutSuccess} waits. Read their logs in {Path.Combine(Runner.AgentsDirectory, "logs")}.");

        // A human can commit to the base branch, open a branch or delete one at any time. A problem there waits for them.
        if ((await PrepareBranch() ?? await FollowBase(ct)) is { } obstacle)
        {
            if (options.Once || _named is not null)
                return await Stop(obstacle);
            if (_told.Add(obstacle))
                await Env.Out.WriteLineAsync($"Waiting: {obstacle}");
            await Wait(options.Poll, ct);
            return null;
        }

        if (await ShareBuilt(view, ct))
            return null; // the list changed
        if (await MergeFinished(ct))
            return null; // the shared branch follows first

        if (_named is not null && view.Features.Single() is { State: HandOffState.Finished } done)
        {
            if (done.Status != WorkItemStatus.Completed)
                return await Stop($"{Name(done)} is {done.Status}.");
            if (_notMerged.TryGetValue(done.Ref, out var left))
                return await Stop($"{Name(done)} is complete, but not merged: {left}");
            await Env.Out.WriteLineAsync($"{Name(done)} is complete, after {_sessions} session(s).");
            return 0;
        }
        if (_sessions >= Limits.MaxSessions)
            return await Stop($"the limit of {Limits.MaxSessions} sessions is reached (--max-sessions).");

        // New work would be built on the code of a feature that nobody wants any more.
        if (await HoldsCancelled(ct) is { } cancelled)
        {
            if (options.Once || _named is not null)
                return await Stop(cancelled);
            if (_told.Add(cancelled))
                await Env.Out.WriteLineAsync($"Waiting: {cancelled}");
            await Wait(options.Poll, ct);
            return null;
        }

        var waiting = view.Features.Count(f => f.State == HandOffState.WaitsForApproval);
        var full = view.Settings.PauseWhenWaiting > 0 && waiting >= view.Settings.PauseWhenWaiting && _named is null;
        var notNow = await NotNow(view);
        if (!full && await Next(notNow, ct) is var (agent, job))
        {
            _told.Remove("waiting"); // say it again after this work
            _current = (Agents[agent].Queue, job);
            var reference = WorkItem.RefFor(job.WorkItemId);
            _sessionsOf[reference] = _sessionsOf.GetValueOrDefault(reference) + 1;
            var jobProblem = await DoJob(agent, job, ct);
            _current = null;
            return jobProblem is null ? null : await Stop(jobProblem);
        }

        if (_named is { } id)
        {
            // Read again: the feature can be left for a human since the look above.
            var feature = (await Agents[0].Queue.HandOff(id.ToString(), ct)).HandOff?.Features.Single();
            if (feature?.State != HandOffState.WaitsForApproval)
                return await Stop(feature is null ? "the feature could not be read." : $"{Name(feature)}: {Why(feature, notNow)}.");
            await Env.Out.WriteLineAsync($"{Name(feature)}: {feature.Reason}. Its code is on {_branch}. After your approval, run this again.");
            return 0;
        }
        foreach (var feature in view.Features.Where(f => f.State != HandOffState.Ready || notNow.ContainsKey(f.Id)))
        {
            var line = $"Waits: {Name(feature)}: {Why(feature, notNow)}.";
            if (_told.Add(line))
                await Env.Out.WriteLineAsync(line);
        }
        if (options.Once)
        {
            await Env.Out.WriteLineAsync($"No approved feature is ready, after {_sessions} session(s).");
            return 0;
        }
        if (_told.Add("waiting"))
        {
            await Env.Out.WriteLineAsync(full
                ? $"{waiting} built features wait for your approval, so no new work starts (agents.pause-when-waiting). This uses no tokens. Ctrl+C stops it."
                : "No approved feature is ready. Waiting for the next one: this uses no tokens. Ctrl+C stops it.");
        }
        await Wait(options.Poll, ct);
        return null;
    }

    protected override async Task<Claimed?> Claim(IAgentQueue queue, IReadOnlySet<Guid> skip, CancellationToken ct) =>
        (await queue.ClaimNext(skip, ct, JobSource.HandOff, _named)).Job;

    /// <summary>The next job. After a failed session, another feature comes first: when that one fails too, the cause is not the feature.</summary>
    private async Task<(int Agent, Claimed Job)?> Next(IReadOnlyDictionary<Guid, string> notNow, CancellationToken ct)
    {
        var skip = notNow.Keys.ToHashSet();
        if (_tryOthersFirst is { } failed)
        {
            _tryOthersFirst = null;
            if (await NextJob(skip.Append(failed).ToHashSet(), ct) is { } other)
                return other;
        }
        return await NextJob(skip, ct);
    }

    /// <summary>Ready features that cannot start in this repository now, with the reason.</summary>
    private async Task<Dictionary<Guid, string>> NotNow(HandOffView view)
    {
        var reasons = new Dictionary<Guid, string>();
        foreach (var feature in view.Features.Where(f => f.State == HandOffState.Ready))
        {
            var branch = SessionRunner.BranchOf(feature.Ref);
            if (await FolderOf(branch) is { } folder && !IsOurs(folder))
            {
                reasons[feature.Id] = $"its branch {branch} is open in {folder}. Commit your work there, then switch to {_base}";
                continue;
            }
            if (feature.Job is not (WorkItem.DesignJob or WorkItem.BuildJob) || options.AllowMissingCode)
                continue;
            foreach (var needed in (feature.Needs ?? []).Where(n => !n.IsFromOutside))
            {
                // A commit that changes only documents, such as the feature file, is not the code.
                string[] log = ["log", "-1", "--fixed-strings", "--regexp-ignore-case", $"--grep={needed.Ref}", "--format=%H", _branch, "--", ":(top)", ":(top,exclude)docs"];
                if ((await Git.Run(Runner.Repository, log)).Output.Length > 0)
                    continue;
                reasons[feature.Id] = $"it needs the code of {needed.Ref} \"{needed.Title}\", and no commit with code of it is on {_branch} here. "
                    + $"Pull or merge that code into {_base}. When it is here without its ref in a commit message, use --allow-missing-code";
                break;
            }
        }
        return reasons;
    }

    private bool IsOurs(string folder) =>
        Path.GetFullPath(folder).StartsWith(Path.GetFullPath(Runner.AgentsDirectory) + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    protected override async Task<bool> IsCompleted(IAgentQueue queue, Claimed job, CancellationToken ct) =>
        (await queue.HandOff(job.WorkItemId.ToString(), ct)).HandOff?.Features.Single().Status == WorkItemStatus.Completed;

    // ---- Failures ----

    protected override async Task GiveUp(IAgentQueue queue, Claimed job, string reason, CancellationToken ct)
    {
        if (await queue.LeaveForHuman(job.WorkItemId, reason, ct) is not null)
            await base.GiveUp(queue, job, reason, ct);
    }

    protected override void SessionPassed(Claimed job)
    {
        _failed.Remove(job.WorkItemId);
        _failedInARow.Clear();
        _pauses = 0;
        _noLimit.UnionWith(_limits.Keys.Where(id => id != job.WorkItemId));
        _limits.Clear();
    }

    /// <summary>The same job still waits: the session did nothing, for example because its tools did not start.</summary>
    protected override async Task<bool> MadeProgress(IAgentQueue queue, Claimed job, CancellationToken ct) =>
        (await queue.HandOff(job.WorkItemId.ToString(), ct)).HandOff?.Features.Single() is not { State: HandOffState.Ready } after || after.Job != job.Job;

    /// <summary>
    /// A limit of the AI plan, or failures of different features in a row, are not the feature's fault: wait, and try
    /// again. A feature that fails two times on its own is left for a human.
    /// </summary>
    protected override async Task SessionFailed(IAgentQueue queue, Claimed job, string? log, CancellationToken ct)
    {
        var reference = WorkItem.RefFor(job.WorkItemId);
        if (!_noLimit.Contains(job.WorkItemId) && await SaysLimit(log, ct) && (_limits[job.WorkItemId] = _limits.GetValueOrDefault(job.WorkItemId) + 1) <= MaxLimitPauses)
        {
            _tryOthersFirst = job.WorkItemId; // when another one works, it was no limit
            _pause = FirstPause;
            _tries.Remove(job.WorkItemId);
            if (_told.Add("limit"))
                await Env.Out.WriteLineAsync($"The AI service reports a limit. Trying again every {FirstPause.TotalMinutes:0} minutes. Log: {log}");
            return;
        }
        _told.Remove("limit");
        _failedInARow.Add(job.WorkItemId);
        if (_failedInARow.Count > 1)
        {
            foreach (var id in _failedInARow)
            {
                _failed.Remove(id);
                _tries.Remove(id);
            }
            _failedInARow.Clear();
            _pause = TimeSpan.FromMinutes(Math.Min(60, FirstPause.TotalMinutes * Math.Pow(2, _pauses++)));
            await Env.Out.WriteLineAsync(
                $"Sessions on different features failed one after another, so the features are probably not the cause. Trying again in {_pause.Value.TotalMinutes:0} minutes. Log: {log}");
            return;
        }
        var failures = _failed[job.WorkItemId] = _failed.GetValueOrDefault(job.WorkItemId) + 1;
        if (failures < MaxFailuresOfOneFeature)
        {
            _tryOthersFirst = job.WorkItemId;
            return;
        }
        _failed.Remove(job.WorkItemId);
        _failedInARow.Clear();
        _tries.Remove(job.WorkItemId);
        await GiveUp(queue, job, $"{failures} agent sessions failed on the {job.Job} job. The last log: {log ?? "none"}", ct);
        await Env.Out.WriteLineAsync($"{reference} {job.Job}: {failures} sessions failed, so it is left for you. Log: {log}");
    }

    private static async Task<bool> SaysLimit(string? log, CancellationToken ct) =>
        log is not null && File.Exists(log)
        && (await File.ReadAllLinesAsync(log, ct)).TakeLast(5).Any(line => LimitText().IsMatch(line)); // only the end: an agent can write about limits

    // ---- The feature's branch ----

    /// <summary>
    /// The branch of the feature: the one that a human or an earlier job left (also on origin), or a new one from the shared
    /// branch. Before work on the code, it gets the features that were finished in the meantime.
    /// </summary>
    protected override async Task<(bool Go, string? Problem)> PrepareFeature(IAgentQueue queue, Claimed job, string reference, CancellationToken ct)
    {
        var branch = SessionRunner.BranchOf(reference);
        if (!await BranchExists(branch) && await Sha($"refs/remotes/origin/{branch}") is { Length: > 0 } remote)
            await Git.Run(Runner.Repository, "branch", "--no-track", branch, remote);

        var (worktree, problem) = await Runner.EnsureWorktree(reference, _branch, ct);
        if (worktree is null)
        {
            _skip.Add(job.WorkItemId);
            await queue.Release(job.WorkItemId, ct);
            await Env.Out.WriteLineAsync($"{reference} is left out in this run: {problem}.");
            return (false, null);
        }
        await Git.Run(Runner.Repository, "config", $"branch.{branch}.{BranchMark}", job.WorkItemId.ToString());

        // Its code is on the shared branch already when a human sent it back: then it stays without the features after it, so
        // it can go to the base branch before them. A conflict is left for the merge, which names the files.
        var merging = (await Git.Run(worktree, "rev-parse", "--verify", "--quiet", "MERGE_HEAD")).ExitCode == 0;
        var shared = (await Git.Run(Runner.Repository, "config", "--get", $"branch.{branch}.{SharedMark}")).ExitCode == 0;
        if (!merging && job.Job is WorkItem.AnalyzeJob or WorkItem.DesignJob or WorkItem.BuildJob
            && (await Git.Run(worktree, "merge", "--no-edit", shared ? _base : _branch)).ExitCode != 0)
            await Git.Run(worktree, "merge", "--abort");
        return (true, null);
    }

    /// <summary>
    /// Puts features that wait for a human's approval on the shared branch, so the next features build on their code. One that
    /// does not work there goes back to build. Returns whether one did.
    /// </summary>
    private async Task<bool> ShareBuilt(HandOffView view, CancellationToken ct)
    {
        foreach (var feature in view.Features.Where(f => f is { IsBuilt: true, State: HandOffState.WaitsForApproval }))
        {
            var branch = SessionRunner.BranchOf(feature.Ref);
            if (!await BranchExists(branch) || await IsAncestor(branch, _branch))
                continue;
            if (await FailedBefore(_branch, branch))
                continue;
            var merged = await NotReviewed(branch) is { } unseen ? new Merged("", "", Reason: unseen)
                : await MergeAndCheck(_branch, branch, $"Merge {feature.Ref}: {feature.Title}", feature.Ref, null, ct);
            if (merged.Reason is { } reason)
            {
                if (await BackToBuild(Agents[0].Queue, feature.Id, feature.Ref, feature.Title, _branch, reason, ct) is not { } refused)
                    return true;
                await NotMerged(feature.Ref, refused, merged);
            }
            else if ((merged.Problem ?? await Move(_branch, merged.Commit!, merged.Into)) is { } problem)
            {
                await NotMerged(feature.Ref, problem, merged);
            }
            else
            {
                await Joined(feature.Id, branch, merged);
                await Report(feature, merged, $"It waits for your approval. Test {_branch}, then: /hand-off approve {feature.Ref}", ct);
            }
        }
        return false;
    }

    // ---- To the base branch ----

    protected override async Task<string?> Finish(string reference, string title, Merged? tested, CancellationToken ct)
    {
        await FinishOne(reference, title, tested, ct);
        return null; // what does not merge is told, and tried again: it does not stop the other features
    }

    /// <summary>
    /// Finished features whose code is not where it belongs yet: a run was stopped, the base branch was busy, or a feature
    /// before it waited for approval. Returns whether one moved.
    /// </summary>
    private async Task<bool> MergeFinished(CancellationToken ct)
    {
        var moved = false;
        var (_, marks) = await Git.Run(Runner.Repository, "config", "--get-regexp", $"^branch\\..*\\.{BranchMark}$");
        foreach (var line in Lines(marks))
        {
            if (Guid.TryParse(line.Split(' ')[^1], out var id)
                && (await Agents[0].Queue.HandOff(id.ToString(), ct)).HandOff?.Features.Single() is { Status: WorkItemStatus.Completed } feature)
                moved |= await FinishOne(feature.Ref, feature.Title, null, ct);
        }
        return moved;
    }

    private async Task<bool> FinishOne(string reference, string title, Merged? tested, CancellationToken ct)
    {
        var branch = SessionRunner.BranchOf(reference);
        if (!await BranchExists(branch))
            return false; // its jobs changed no file
        if (await IsAncestor(branch, Limits.MergeToBase ? _base : _branch))
        {
            await Forget(reference, ct); // it is there already
            return false;
        }
        var feature = (await Agents[0].Queue.HandOff(reference, ct)).HandOff?.Features.Single();
        if (Limits.MergeToBase)
        {
            Merged? now = null;
            var problem = await NotReviewed(branch) ?? await BringsBackRemoved(branch) ?? await HoldsUnfinished(branch, reference, ct) ?? await Busy(_base)
                ?? (await FailedBefore(_base, branch) ? _notMerged.GetValueOrDefault(reference, "it did not merge.") : null);
            if (problem is null)
            {
                now = await MergeAndCheck(_base, branch, $"Merge {reference}: {title}", reference, tested, ct);
                problem = now.Problem ?? (now.Reason is { } reason ? reason + $"\nIt is complete already, so a human merges {branch} into {_base}." : null)
                    ?? await Move(_base, now.Commit!, now.Into);
            }
            if (problem is null)
            {
                await Forget(reference, ct);
                await Report(feature, now!, $"It is merged into {_base} ({now!.Commit![..10]}). Undo it with: git revert -m 1 {now.Commit[..10]}", ct);
                return true;
            }
            await NotMerged(reference, problem, now);
        }

        // Its code is needed by the next features, also when it cannot go to the base branch now, or a human merges it.
        if (!await IsAncestor(branch, _branch))
        {
            if (await FailedBefore(_branch, branch))
                return false;
            var merged = await MergeAndCheck(_branch, branch, $"Merge {reference}: {title}", reference, null, ct);
            if ((merged.Problem ?? merged.Reason ?? await Move(_branch, merged.Commit!, merged.Into)) is { } problem)
            {
                await NotMerged(reference, problem, merged);
                return false;
            }
            if (feature is not null)
                await Joined(feature.Id, branch, merged);
            if (!Limits.MergeToBase)
                await Report(feature, merged, $"It is on {_branch} and on its own branch {branch}. You merge it into {_base}", ct);
        }
        if (!Limits.MergeToBase)
            await Forget(reference, ct);
        return false;
    }

    /// <summary>The code is where it belongs: no later turn looks at the feature again.</summary>
    private async Task Forget(string reference, CancellationToken ct)
    {
        _notMerged.Remove(reference);
        await Git.Run(Runner.Repository, "config", "--unset", $"branch.{SessionRunner.BranchOf(reference)}.{BranchMark}");
        await Runner.CleanUp(reference, RemoveWhenIn, Agents[0].Session.Ignored, ct);
    }

    // ---- Which features a branch holds ----

    private sealed record JoinedFeature(string Line, Guid Id, string Tip, string Merge);

    private async Task Joined(Guid id, string branch, Merged merged)
    {
        await Git.Run(Runner.Repository, "config", $"branch.{branch}.{SharedMark}", "true");
        await Git.Run(Runner.Repository, "config", "--add", JoinedKey, $"{id} {merged.From} {merged.Commit}");
    }

    /// <summary>The features that joined the shared branch, and whose code this branch holds and the base branch does not.</summary>
    private async Task<List<JoinedFeature>> JoinedIn(string branch)
    {
        var held = new List<JoinedFeature>();
        foreach (var line in await Values(JoinedKey))
        {
            if (line.Split(' ') is not [var id, var tip, var merge] || !Guid.TryParse(id, out var feature))
                continue;
            if (await IsAncestor(tip, _base))
                await Git.Run(Runner.Repository, "config", "--unset-all", JoinedKey, line); // finished: nothing asks for it again
            else if (await IsAncestor(tip, branch))
                held.Add(new JoinedFeature(line, feature, tip, merge));
        }
        return held;
    }

    /// <summary>A human took the feature's code out of the branch, with git revert of its merge commit.</summary>
    private async Task<bool> TakenOut(JoinedFeature feature, string branch) =>
        (await Git.Run(Runner.Repository, "log", "-1", "--format=%H", $"--grep=This reverts commit {feature.Merge}", $"{_base}..{branch}")).Output.Length > 0;

    /// <summary>
    /// A feature is built on the ones before it. While one of those is not finished and merged, this one waits, or it would bring
    /// code to the base branch that nobody approved. When the program cannot find out, it waits too.
    /// </summary>
    private async Task<string?> HoldsUnfinished(string branch, string reference, CancellationToken ct)
    {
        foreach (var joined in await JoinedIn(branch))
        {
            var other = WorkItem.RefFor(joined.Id);
            if (other.Equals(reference, StringComparison.OrdinalIgnoreCase) || await TakenOut(joined, branch))
                continue;
            if ((await Agents[0].Queue.HandOff(joined.Id.ToString(), ct)).HandOff?.Features.Single() is not { } before)
                return $"it is built on {other}, and the state of that one could not be read";
            if (before.State == HandOffState.WaitsForApproval)
                return $"it is built on {Name(before)}, which is not finished: approve that one first";
            if (before.State == HandOffState.Finished && before.Status != WorkItemStatus.Completed)
                return $"it is built on {Name(before)}, which is {before.Status}. Switch to {branch}, take that code out (git revert -m 1 {joined.Merge[..10]}), and switch back";
            if (before.Status != WorkItemStatus.Completed)
                return $"it is built on {Name(before)}, which is not finished ({before.Status})";
            if (await BranchExists(SessionRunner.BranchOf(other)) && !await IsAncestor(SessionRunner.BranchOf(other), _base))
                return $"it is built on {Name(before)}, which is not merged yet";
        }
        return null;
    }

    /// <summary>Why no new work can start on the shared branch, or null: it holds the code of a feature that was cancelled.</summary>
    private async Task<string?> HoldsCancelled(CancellationToken ct)
    {
        foreach (var joined in await JoinedIn(_branch))
        {
            if ((await Agents[0].Queue.HandOff(joined.Id.ToString(), ct)).HandOff?.Features.Single() is { State: HandOffState.Finished } feature
                && feature.Status != WorkItemStatus.Completed && !await TakenOut(joined, _branch))
            {
                return $"{Name(feature)} is {feature.Status}, and its code is still on {_branch}. Take it out: git switch {_branch}, git revert -m 1 {joined.Merge[..10]}, "
                    + $"run the tests, and git switch {_base}";
            }
        }
        return null;
    }

    private async Task<bool> FailedBefore(string into, string branch) =>
        _failedMerges.TryGetValue((await Sha(into), await Sha(branch)), out var at) && Waited - at < TryAgainAfter;

    private async Task NotMerged(string reference, string problem, Merged? tried)
    {
        _notMerged[reference] = problem;
        if (tried is { Reason: not null, Into.Length: > 0 })
            _failedMerges[(tried.Into, tried.From)] = Waited;
        if (_told.Add(reference + problem))
            await Env.Out.WriteLineAsync($"{reference} is not merged yet: {problem}");
    }

    // ---- What the user reads ----

    /// <summary>A short report of one feature: on the screen, and in a file next to the repository.</summary>
    private async Task Report(HandOffFeature? feature, Merged merged, string where, CancellationToken ct)
    {
        if (feature is null)
            return;
        var (_, changed) = await Git.Run(Runner.Repository, "diff", "--shortstat", merged.Into, merged.Commit!);
        var sessions = _sessionsOf.TryGetValue(feature.Ref, out var count) ? $" {count} session(s) in this run." : "";
        var text = $"{Name(feature)}\n  {where}.\n  {(changed.Length > 0 ? changed : "No file changed")}.{sessions}"
            + (string.IsNullOrWhiteSpace(feature.AsBuilt) ? "" : $"\n  Different from the design: {feature.AsBuilt.ReplaceLineEndings("\n    ")}");
        await Env.Out.WriteLineAsync($"Report: {text}");
        await File.AppendAllTextAsync(Path.Combine(Runner.AgentsDirectory, ReportFile), $"## {clock.GetLocalNow():yyyy-MM-dd HH:mm} {text}\n\n", ct);
    }

    private static string? Blocked(HandOffView view) => view.Blockers.Count == 0 ? null
        : $"the project's settings do not allow it: {string.Join("; ", view.Blockers)}. A human changes them, for example with /hand-off.";

    private static string Name(HandOffFeature feature) => $"{feature.Ref} \"{feature.Title}\"";

    private static string Why(HandOffFeature feature, IReadOnlyDictionary<Guid, string> notNow) =>
        feature.Reason ?? notNow.GetValueOrDefault(feature.Id) ?? $"it is {feature.Status}, and no agent can take it";

    [GeneratedRegex("usage limit reached|(session|weekly|5-hour|spending|usage) limit (is )?reached|hit your .{0,30}limit|rate_limit_error|overloaded_error|API Error: (429|529)|credit balance is too low|exceeded your current quota", RegexOptions.IgnoreCase)]
    private static partial Regex LimitText();
}
