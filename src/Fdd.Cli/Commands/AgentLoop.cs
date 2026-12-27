using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Visions.Queries.GetVision;

namespace Fdd.Cli.Commands;

/// <summary>
/// `fdd agent loop`: agents work towards the approved vision until it is achieved. Each turn takes one job on a feature
/// of the vision; when no feature is open, one agent checks the vision's criteria and adds the features that are
/// missing. The code of the vision is on one branch, fdd/vis-..., and a feature joins it only when it merges and the
/// project's own checks pass there. When the vision is achieved, that branch is merged into the base branch, after the
/// checks passed on the result (git.feature-branches off: a human merges it).
/// </summary>
internal sealed class AgentLoop(
    CliEnvironment env, IReadOnlyList<(IAgentQueue Queue, SessionSetup Session)> agents, SessionRunner runner,
    string baseBranch, LoopLimits limits, TimeProvider clock)
    : BranchLoop("fdd agent loop", env, agents, runner, baseBranch, limits)
{
    protected override async Task<Claimed?> Claim(IAgentQueue queue, IReadOnlySet<Guid> skip, CancellationToken ct) =>
        (await queue.ClaimNext(skip, ct, JobSource.Vision)).Job;

    protected override async Task<bool> IsCompleted(IAgentQueue queue, Claimed job, CancellationToken ct) =>
        (await queue.Vision(ct)).Vision?.Features.FirstOrDefault(f => f.Id == job.WorkItemId) is { Status: WorkItemStatus.Completed };

    /// <summary>Runs until the vision is achieved (0) or something stops the loop (1).</summary>
    public async Task<int> Run(CancellationToken ct)
    {
        var (vision, problem) = await Agents[0].Queue.Vision(ct);
        if (vision is null)
            return await Stop(problem ?? "there is no vision.");
        _branch = $"fdd/{vision.Ref.ToLowerInvariant()}";
        if (vision.Status == VisionStatus.Draft)
            return await Stop($"the vision \"{vision.Title}\" is a draft. A human approves it with /vision.");
        if (vision.Status == VisionStatus.Achieved)
            return await UseBase() is { } baseGone ? await Stop(baseGone) : await Achieved(vision, ct);

        if ((await UseBase() ?? await PrepareBranch()) is { } branchProblem)
            return await Stop(branchProblem);
        await Env.Out.WriteLineAsync(
            $"Vision {vision.Ref}: \"{vision.Title}\", {vision.Criteria.Count(c => c.IsMet)} of {vision.Criteria.Count} criteria met. The code goes to the branch {_branch}.");
        await Env.Out.WriteLineAsync(
            $"Limits: {Limits.MaxSessions} sessions, {Limits.Duration.TotalHours:0.#} hours, {vision.MaxFeatures} features. Tests: {(Limits.Checks.Count > 0 ? string.Join("; ", Limits.Checks.Select(c => string.Join(' ', c))) : "none (--no-verify)")}.");
        foreach (var pause in vision.Pauses ?? [])
            await Env.Out.WriteLineAsync($"The loop will wait here: {pause}.");

        // Agents build on the vision's branch: when its tests fail already, every feature would fail them too.
        if ((await FollowBase(ct) ?? await VerifyBranch(ct)) is { } baseProblem)
            return await Stop(baseProblem);

        // A loop that was stopped can leave a completed feature that never joined the vision's branch.
        foreach (var done in vision.Features.Where(f => f.Status == WorkItemStatus.Completed))
        {
            if (await Join(done.Ref, done.Title, null, ct) is { } joinProblem)
                return await Stop($"{done.Ref} \"{done.Title}\" is complete, but does not join {_branch}. {joinProblem}");
        }

        var started = clock.GetTimestamp();
        while (true)
        {
            (vision, problem) = await Agents[0].Queue.Vision(ct);
            if (vision is null)
                return await Stop(problem ?? "there is no vision.");
            if (vision.Status == VisionStatus.Achieved)
                return await Achieved(vision, ct);
            if (vision.Status != VisionStatus.Approved)
                return await Stop("a human changed the vision, so it is a draft again. Approve it to go on.");
            if (vision.Blockers is { Count: > 0 } blockers)
                return await Stop($"the project's settings do not allow it: {string.Join("; ", blockers)}. A human changes them, for example with /setup-project.");
            if (_sessions >= Limits.MaxSessions)
                return await Stop($"the limit of {Limits.MaxSessions} sessions is reached (--max-sessions).");
            if (clock.GetElapsedTime(started) >= Limits.Duration)
                return await Stop($"the limit of {Limits.Duration.TotalHours:0.#} hours is reached (--hours).");
            if (_failures >= MaxFailuresInARow)
                return await Stop($"{MaxFailuresInARow} sessions in a row failed. Read their logs.");

            // New work on the base branch comes in at once, so the last merge stays small.
            if ((await PrepareBranch() ?? await FollowBase(ct)) is { } followProblem)
                return await Stop(followProblem);

            if (await NextJob(new HashSet<Guid>(), ct) is var (agent, job))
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

    // ---- A round: check the vision, then plan ----

    /// <summary>One agent checks the criteria on the vision's branch and adds the features that are missing.</summary>
    private async Task<string?> PlanRound(VisionView before, CancellationToken ct)
    {
        string? refused = null;
        for (var agent = 0; agent < Agents.Count; agent++)
        {
            var (queue, session) = Agents[agent];
            if (await queue.StartVisionRound(ct) is { } refusal)
            {
                refused ??= refusal;
                continue;
            }

            await Env.Out.WriteLineAsync($"Round {before.Rounds + 1}: {queue.AgentName} checks the vision and plans.");
            _sessions++;
            _nextAgent = 0;
            if (!await Runner.RunVisionRound(before.Ref, queue, session, _branch, ct))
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

    private async Task<int> Achieved(VisionView vision, CancellationToken ct)
    {
        await Env.Out.WriteLineAsync($"The vision \"{vision.Title}\" is achieved, after {_sessions} session(s) in this run:");
        foreach (var criterion in vision.Criteria)
            await Env.Out.WriteLineAsync($"  {criterion.Number}. {criterion.Text}: {criterion.Evidence}");
        if (!Limits.MergeToBase)
        {
            await Env.Out.WriteLineAsync($"Test the branch {_branch} yourself, then merge it into {_base}.");
            return 0;
        }
        if (!await BranchExists(_branch) || await IsAncestor(_branch, _base))
        {
            await Env.Out.WriteLineAsync($"Its code is on {_base}.");
            return 0;
        }
        if ((await Busy(_base) ?? await BringsBackRemoved(_branch)) is { } busy)
            return await Stop($"the vision is not merged yet: {busy}");
        var merged = await MergeAndCheck(_base, _branch, $"Merge {vision.Ref}: {vision.Title}", vision.Ref, null, ct);
        if ((merged.Problem ?? merged.Reason ?? await Move(_base, merged.Commit!, merged.Into)) is { } problem)
            return await Stop($"the vision is not merged into {_base}: {problem}");
        await Env.Out.WriteLineAsync($"The checks passed, and {_branch} is merged into {_base} ({merged.Commit![..10]}). Nothing is pushed. Test it yourself before you release it.");
        return 0;
    }
}
