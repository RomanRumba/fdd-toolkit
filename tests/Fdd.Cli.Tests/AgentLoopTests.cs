using System.Text.Json.Nodes;
using Fdd.Cli.Commands;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Build.Commands.SubmitForReview;
using Fdd.Core.Features.Build.Commands.UpdateTask;
using Fdd.Core.Features.Build.Queries.GetBuild;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.Review.Commands.ConfirmCompletion;
using Fdd.Core.Features.Panel.Commands.RecordPanelVerdict;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.Visions.Commands.ApproveVision;
using Fdd.Core.Features.Visions.Commands.RecordVisionCheck;
using Fdd.Core.Features.Visions.Commands.SaveVision;
using Fdd.Core.Features.Visions.Queries.GetVision;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.RecordHandoff;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.ListComments;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Tests;

/// <summary>`fdd agent loop`: the real rules, database and git; a stand-in does each agent session's work.</summary>
public sealed class AgentLoopTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();
    private readonly List<string> _jobs = [];
    private DatabaseSettings _database = null!;
    private Guid _projectId, _personId, _class;

    private string Repository => _bed.ProjectDirectory;
    private string AgentsDirectory => Repository + ".agents";

    public async ValueTask InitializeAsync()
    {
        Assert.Equal(0, await _bed.Run("init", "--preset", "solo"));
        var args = JsonNode.Parse(await File.ReadAllTextAsync(_bed.McpJsonPath, Ct))!["mcpServers"]!["fdd"]!["args"]!.AsArray()
            .Select(a => a!.GetValue<string>()).ToList();
        _database = new DatabaseSettings(DatabaseProvider.Sqlite, args[args.IndexOf("--db") + 1]);
        _projectId = Guid.Parse(args[args.IndexOf("--project") + 1]);
        _personId = Guid.Parse(args[args.IndexOf("--person") + 1]);

        await GitOk(Repository, "init", "-b", "main");
        await GitOk(Repository, "config", "user.name", "Sam");
        await GitOk(Repository, "config", "user.email", "sam@example.test");
        await GitOk(Repository, "commit", "--allow-empty", "-m", "Start");
        await ReadySetup.Commit(Repository, Ct);

        foreach (var name in new[] { "Agent One", "Agent Two" })
            Assert.Equal(0, await _bed.Run("agent", "add", "--name", name, "--roles", "developer,senior-developer"));
        await Send(_personId, new ChangeSettingCommand(SettingKeys.AgentsAddFeature, "true"));
        await Send(_personId, new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "true"));
        // The agent panel decides every gate, so the loop waits for nobody.
        await Send(_personId, new ChangeSettingCommand(SettingKeys.AgentsApproveFeature, "true"));
        await Send(_personId, new ChangeSettingCommand(SettingKeys.AgentsConfirmAnalysis, "true"));
        _class = (await Send(_personId, new CreateClassCommand("Sale", null))).Value;
        await Send(_personId, new SaveVisionCommand("A shop", "Sell products.", ["A sale has a total.", "A sale has a receipt."], 5));
    }

    public ValueTask DisposeAsync()
    {
        CliTestBed.DeleteFolder(AgentsDirectory);
        _bed.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Agents_build_the_vision_on_its_own_branch_and_code_that_fails_or_conflicts_goes_back_to_build()
    {
        await Send(_personId, new ApproveVisionCommand());
        var branch = "fdd/" + (await Vision()).Ref.ToLowerInvariant();
        var builds = new Dictionary<Guid, int>();
        var rounds = 0;

        _bed.AgentSession = async (session, _) =>
        {
            var folder = session.WorkingDirectory;
            if (session.Command[0] == "check")
            {
                _jobs.Add("verify");
                Assert.Equal(["check", "all"], session.Command);
                Assert.Equal("", session.Environment![TeamAgentQueue.TokenVariable]);
                Directory.CreateDirectory(Path.GetDirectoryName(session.LogPath)!);
                await File.WriteAllTextAsync(session.LogPath, "line 1\nTotalTests.Rounds failed", Ct);
                return File.Exists(Path.Combine(folder, "broken.txt")) ? 1 : 0;
            }
            // On Windows, Claude Code also uses its PowerShell tool, which a Bash rule does not cover.
            foreach (var rule in new[] { "Bash(git:*)", "PowerShell(git *)", "Bash(check:*)", "PowerShell(check *)" })
                Assert.Contains(rule, session.Command);
            var agent = await AgentOf(session);
            if (session.Command.Contains("/vision-work"))
            {
                _jobs.Add("round");
                if (++rounds == 1)
                {
                    await Add(agent, "Total", 1);
                    await Add(agent, "Receipt", 2);
                    await Check(agent, false);
                }
                else
                {
                    // The round sees the code of every finished feature.
                    Assert.True(File.Exists(Path.Combine(folder, "Total.cs")) && File.Exists(Path.Combine(folder, "Receipt.cs")));
                    await Check(agent, true);
                }
                return 0;
            }

            var id = Guid.Parse(session.Command.Single(a => a.StartsWith("/agent-work ", StringComparison.Ordinal))["/agent-work ".Length..]);
            var feature = (await Vision()).Features.Single(f => f.Id == id);
            var job = await DoRecordedJob(agent, feature);
            _jobs.Add($"{feature.Title} {job}");
            if (job == "build")
            {
                var attempt = builds[id] = builds.GetValueOrDefault(id) + 1;
                if (feature.Title == "Total")
                {
                    await File.WriteAllTextAsync(Path.Combine(folder, "Total.cs"), "total", Ct);
                    if (attempt == 1)
                        await File.WriteAllTextAsync(Path.Combine(folder, "broken.txt"), "x", Ct);
                    else
                        File.Delete(Path.Combine(folder, "broken.txt"));
                }
                else if (attempt == 1)
                {
                    await File.WriteAllTextAsync(Path.Combine(folder, "Receipt.cs"), "receipt", Ct);
                    await CommitOnBranch(branch, "Receipt.cs", "another receipt"); // the branch moves meanwhile: a conflict
                }
                else
                {
                    await GitOk(folder, "merge", "-X", "ours", "--no-edit", branch);
                    return 0;
                }
                await GitOk(folder, "add", "*.cs", "*.txt");
                await GitOk(folder, "commit", "-a", "-m", $"{feature.Ref}: {feature.Title}");
            }
            return 0;
        };

        // git add needs a *.txt to exist: keep one tracked from the start.
        await File.WriteAllTextAsync(Path.Combine(Repository, "notes.txt"), "n", Ct);
        await GitOk(Repository, "add", "notes.txt");
        await GitOk(Repository, "commit", "-m", "Notes");
        var main = await GitOk(Repository, "rev-parse", "main");

        var exit = await _bed.Run("agent", "loop", "--verify", "check all");

        Assert.True(exit == 0, _bed.Out.ToString() + _bed.Error);
        // One feature is finished before the next one starts to build, and fresh agents decide each gate: three of them for code.
        string[] Panel(string title) => [$"{title} panel-security", $"{title} panel-hosting", $"{title} panel-coding"];
        Assert.Equal(
        [
            "verify", "round", "Total panel-general", "Receipt panel-general",
            "Total analyze", "Total panel-general", "Total design", "Total panel-general", "Total build", .. Panel("Total"), "verify", "Total build", .. Panel("Total"), "verify", "Total complete",
            "Receipt analyze", "Receipt panel-general", "Receipt design", "Receipt panel-general", "Receipt build", .. Panel("Receipt"), "Receipt build", .. Panel("Receipt"), "verify", "Receipt complete", "round",
        ], _jobs);
        var vision = await Vision();
        Assert.Equal(VisionStatus.Achieved, vision.Status);
        Assert.All(vision.Features, f => Assert.Equal(WorkItemStatus.Completed, f.Status));

        Assert.NotEqual(main, await GitOk(Repository, "rev-parse", "main")); // the achieved vision is merged
        Assert.Equal("receipt", await GitOk(Repository, "show", "main:Receipt.cs"));
        Assert.Equal("receipt", await GitOk(Repository, "show", $"{branch}:Receipt.cs"));
        Assert.NotEqual(0, (await Git.Run(Repository, "show", $"{branch}:broken.txt")).ExitCode);
        Assert.Equal(branch, (await GitOk(Repository, "branch", "--list", "fdd/*", "--format=%(refname:short)")).Trim());
        Assert.False(Directory.Exists(Path.Combine(AgentsDirectory, "verify")));

        var comments = await Comments(vision.Features.Single(f => f.Title == "Total").Id);
        Assert.Contains(comments, c => c.Contains("TotalTests.Rounds failed"));
        Assert.Contains(await Comments(vision.Features.Single(f => f.Title == "Receipt").Id), c => c.Contains("conflicts with") && c.Contains("Receipt.cs"));
        Assert.Contains("is merged into main", _bed.Out.ToString());
    }

    [Fact]
    public async Task The_loop_starts_only_with_a_test_command_an_approved_vision_and_the_settings_it_needs()
    {
        _bed.AgentSession = (_, _) => throw new InvalidOperationException("No session should start.");

        Assert.Equal(2, await _bed.Run("agent", "loop"));
        Assert.Contains("--verify", _bed.Error.ToString());

        Assert.Equal(1, await _bed.Run("agent", "loop", "--verify", "check"));
        Assert.Contains("is a draft", _bed.Out.ToString());

        await Send(_personId, new ApproveVisionCommand());
        await Send(_personId, new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "false"));
        Assert.Equal(1, await _bed.Run("agent", "loop", "--no-verify"));
        Assert.Contains("agents.complete-feature is false", _bed.Out.ToString());
    }

    [Fact]
    public async Task The_loop_does_not_start_before_the_setup_is_ready_and_the_tests_pass_on_the_base()
    {
        await Send(_personId, new ApproveVisionCommand());
        var hosting = Path.Combine(Repository, "docs", "hosting-stack.md");
        await File.WriteAllTextAsync(hosting, "# Hosting stack\n\n## Where it runs\n\n<!-- Servers -->\n\n## Environments\n\n## Limits\n", Ct);
        await GitOk(Repository, "commit", "-am", "Hosting back to the template");
        _bed.AgentSession = (_, _) => throw new InvalidOperationException("No session should start.");

        Assert.Equal(1, await _bed.Run("agent", "loop", "--no-verify"));
        Assert.Contains("docs/hosting-stack.md: \"Where it runs\" is still the template.", _bed.Error.ToString());

        await ReadySetup.Commit(Repository, Ct);
        _bed.AgentSession = (session, _) =>
        {
            Assert.Equal(["check"], session.Command);
            return Task.FromResult<int?>(1);
        };
        Assert.Equal(1, await _bed.Run("agent", "loop", "--verify", "check"));
        Assert.Contains("the checks fail on fdd/vis-", _bed.Out.ToString());
        Assert.Contains("before any agent works", _bed.Out.ToString());
    }

    [Fact]
    public async Task The_loop_stops_when_a_round_adds_nothing()
    {
        await Send(_personId, new ApproveVisionCommand());
        _bed.AgentSession = async (session, _) =>
        {
            await Check(await AgentOf(session), false);
            return 0;
        };

        Assert.Equal(1, await _bed.Run("agent", "loop", "--no-verify"));

        Assert.Contains("the round added no features", _bed.Out.ToString());
        Assert.Contains("2. A sale has a receipt. (Missing.)", _bed.Out.ToString());
        Assert.Contains("after 1 session(s)", _bed.Out.ToString());
    }

    [Fact]
    public async Task A_job_that_makes_no_progress_is_left_for_a_human_and_a_limit_stops_the_loop()
    {
        await Send(_personId, new ApproveVisionCommand());
        var id = await Add(_personId, "Total", 1);
        _bed.AgentSession = (_, _) => Task.FromResult<int?>(0); // ends well, but does nothing

        Assert.Equal(1, await _bed.Run("agent", "loop", "--no-verify", "--max-sessions", "2"));
        Assert.Contains("the limit of 2 sessions", _bed.Out.ToString());

        Assert.Equal(1, await _bed.Run("agent", "loop", "--no-verify"));
        Assert.Contains("wait for a human", _bed.Out.ToString());
        Assert.Contains("after 3 session(s)", _bed.Out.ToString());
        Assert.Contains(await Comments(id), c => c.Contains("tried the analyze job 3 times"));

        _bed.AgentSession = (_, _) => Task.FromResult<int?>(1);
        Assert.Equal(1, await _bed.Run("agent", "loop", "--no-verify"));
        Assert.Contains("3 sessions in a row failed", _bed.Out.ToString());
    }

    // ---- The stand-in agent ----

    private const string Handoff = "Done as the job asks. The next stage checks the result and goes on from here.";

    /// <summary>
    /// Does the job that the runner claimed on the feature, as the agent, in the record only, with a hand-off before each
    /// stage ends. Returns the job.
    /// </summary>
    private async Task<string> DoRecordedJob(Guid agent, VisionFeature feature)
    {
        var id = feature.Id;
        var claimed = await Send(agent, new ClaimJobCommand(id)); // renews the runner's claim, as /agent-work does
        Ok(claimed);
        var job = claimed.Value.Job;
        if (job is "analyze" or "design" or "build")
            Ok(await Send(agent, new RecordHandoffCommand(id, job, Handoff)));
        switch (job)
        {
            case "analyze":
                Ok(await Send(agent, new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")], _class, [_class], [], [],
                    Difficulty.Low, 0.1, "Reasons.")));
                return job;
            case "design":
                Ok(await Send(agent, new SaveDesignCommand(id, "Approach.", ["Write it"], null)));
                return job;
            case "build":
                await using (var services = CliServices.For(_database, _projectId, agent))
                await using (var scope = services.CreateAsyncScope())
                {
                    var build = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new GetBuildQuery(id), Ct);
                    foreach (var task in build.Value.Tasks.Where(t => t.Status != WorkItemTaskStatus.Done))
                        Ok(await Send(agent, new UpdateTaskCommand(id, task.Id, WorkItemTaskStatus.Done)));
                }
                Ok(await Send(agent, new SubmitForReviewCommand(id, "Done.", "None.", FeatureFile: "# Final")));
                return job;
            case "complete":
                Ok(await Send(agent, new ConfirmCompletionCommand(id, "# Final")));
                return job;
            default:
                var expert = WorkItem.ExpertOfJob(job);
                Assert.True(expert is not null, $"Not a job of the stand-in: {job}");
                Ok(await Send(agent, new RecordPanelVerdictCommand(id, expert, PanelOutcome.Clear, "Checked the change: nothing to fix.")));
                return job;
        }
    }

    private async Task<Guid> Add(Guid author, string title, int criterion)
    {
        var id = (await Send(author, new CreateFeatureCommand(title, "", null, criterion))).Value;
        Ok(await Send(author, new SaveDraftCommand(id, $"# {title}")));
        Ok(await Send(author, new SubmitFeatureCommand(id, [])));
        return id;
    }

    private async Task Check(Guid agent, bool met) => Ok(await Send(agent, new RecordVisionCheckCommand(
        [new CriterionResult(1, met, met ? "Ran it." : "Missing."), new CriterionResult(2, met, met ? "Ran it." : "Missing.")])));

    /// <summary>Whom the session acts as, from the MCP config the runner gave it.</summary>
    private static async Task<Guid> AgentOf(AgentSession session)
    {
        var config = JsonNode.Parse(await File.ReadAllTextAsync(session.Command.Single(a => a.EndsWith(".json", StringComparison.Ordinal)), Ct));
        var args = config!["mcpServers"]!["fdd"]!["args"]!.AsArray().Select(a => a!.GetValue<string>()).ToList();
        return Guid.Parse(args[args.IndexOf("--person") + 1]);
    }

    private async Task CommitOnBranch(string branch, string file, string content)
    {
        var folder = Path.Combine(AgentsDirectory, "other");
        await GitOk(Repository, "worktree", "add", folder, branch);
        await File.WriteAllTextAsync(Path.Combine(folder, file), content, Ct);
        await GitOk(folder, "add", file);
        await GitOk(folder, "commit", "-m", "Meanwhile");
        await GitOk(Repository, "worktree", "remove", "--force", folder);
    }

    // ---- Helpers ----

    private static void Ok(Result result) => Assert.True(result.IsSuccess, result.IsSuccess ? "" : result.Error!.Message);

    private async Task<TResult> Send<TResult>(Guid person, ICommand<TResult> command) where TResult : Result, IFailable<TResult>
    {
        await using var services = CliServices.For(_database, _projectId, person);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, Ct);
    }

    private async Task<VisionView> Vision()
    {
        await using var services = CliServices.For(_database, _projectId, _personId);
        await using var scope = services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new GetVisionQuery(), Ct)).Value;
    }

    private async Task<List<string>> Comments(Guid id)
    {
        await using var services = CliServices.For(_database, _projectId, _personId);
        await using var scope = services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new ListCommentsQuery(id), Ct)).Value.Select(c => c.Body).ToList();
    }

    private static async Task<string> GitOk(string directory, params string[] args)
    {
        var (code, output) = await Git.Run(directory, args);
        Assert.True(code == 0, $"git {string.Join(' ', args)}: {output}");
        return output;
    }
}
