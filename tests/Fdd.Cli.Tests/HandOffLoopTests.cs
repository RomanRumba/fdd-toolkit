using System.Text.Json.Nodes;
using Fdd.Cli.Commands;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Build.Commands.SubmitForReview;
using Fdd.Core.Features.Build.Commands.UpdateTask;
using Fdd.Core.Features.Build.Queries.GetBuild;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.HandOff.Commands.ApproveResult;
using Fdd.Core.Features.HandOff.Commands.LeaveForHuman;
using Fdd.Core.Features.HandOff.Queries.GetHandOff;
using Fdd.Core.Features.Panel.Commands.RecordPanelVerdict;
using Fdd.Core.Features.Review.Commands.ConfirmCompletion;
using Fdd.Core.Features.Review.Commands.ReturnToBuild;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.RecordHandoff;
using Fdd.Core.Features.WorkItems.Commands.ReleaseJob;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Tests;

/// <summary>`fdd agent hand-off`: the real rules, database and git; a stand-in does each agent session's work.</summary>
public sealed class HandOffLoopTests : IAsyncLifetime
{
    private const string Branch = HandOffLoop.Branch;
    private const string Handoff = "Done as the job asks. The next stage checks the result and goes on from here.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();
    private readonly List<string> _jobs = [];
    private readonly Dictionary<Guid, string> _titles = [];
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
        Assert.Equal(0, await _bed.Run("agent", "add", "--name", "Agent One", "--roles", "developer,senior-developer"));
        await Send(_personId, new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "true"));
        _class = (await Send(_personId, new CreateClassCommand("Sale", null))).Value;
        _bed.AgentSession = (session, _) => Session(session);
    }

    public ValueTask DisposeAsync()
    {
        CliTestBed.DeleteFolder(AgentsDirectory);
        _bed.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Agents_finish_the_approved_features_in_order_merge_them_wait_for_the_next_one_and_stop_when_the_user_says_so()
    {
        var total = await Approved("Total");
        var receipt = await Approved("Receipt");
        await Analyze(receipt, total); // a human analyzed it: it builds on Total
        using var stop = new CancellationTokenSource();
        _bed.Stop = stop.Token;
        var waits = 0;
        _bed.Waiter = async (_, ct) =>
        {
            if (++waits == 1)
            {
                // While it waits, the user commits on main and a new feature is approved.
                await Commit(Repository, "human.txt", "FDD setup");
                await Approved("Refund");
            }
            else
            {
                await stop.CancelAsync();
                ct.ThrowIfCancellationRequested();
            }
        };

        var exit = await _bed.Run("agent", "hand-off", "--verify", "check");

        Assert.True(exit == 0, _bed.Out.ToString() + _bed.Error);
        string[] Build(string title) => [$"{title} build", $"{title} panel-security", $"{title} panel-hosting", $"{title} panel-coding", "verify", $"{title} complete"];
        Assert.Equal(
        [
            "verify", "Total analyze", "Total design", .. Build("Total"),
            "Receipt design", .. Build("Receipt"),
            "verify", "Refund analyze", "Refund design", .. Build("Refund"), // the tests run first on the new commit of main
        ], _jobs);
        foreach (var file in new[] { "Total.cs", "Receipt.cs", "Refund.cs", "human.txt" })
        {
            await GitOk(Repository, "show", $"main:{file}");
            Assert.True(File.Exists(Path.Combine(Repository, file))); // main is open here, so its files follow
        }
        Assert.Equal(3, (await GitOk(Repository, "log", "--first-parent", "--merges", "--format=%s", "main")).Split((char)10).Count(l => l.StartsWith("Merge FDD-", StringComparison.Ordinal)));
        Assert.Equal(Branch, (await GitOk(Repository, "branch", "--list", "fdd/*", "--format=%(refname:short)")).Trim());
        Assert.Contains("Waiting for the next one", _bed.Out.ToString());
        Assert.Contains("Stopped by you", _bed.Out.ToString());
        Assert.Equal(WorkItemStatus.Completed, (await Feature(receipt)).Status);

        var report = await File.ReadAllTextAsync(Path.Combine(AgentsDirectory, HandOffLoop.ReportFile), Ct);
        Assert.Contains("\"Receipt\"", report);
        Assert.Contains("git revert -m 1", report);
        Assert.Contains("7 session(s)", report); // Total: analyze, design, build, three experts, complete
    }

    [Fact]
    public async Task A_named_build_of_a_human_goes_on_from_its_branch_and_then_the_loop_ends()
    {
        var other = await Approved("Refund");
        var total = await Approved("Total");
        await Analyze(total);
        await Do(_personId, total); // the design
        Ok(await Send(_personId, new ClaimJobCommand(total))); // the human starts the build
        var reference = WorkItem.RefFor(total);
        await GitOk(Repository, "switch", "-c", SessionRunner.BranchOf(reference));
        await Commit(Repository, "Half.cs", $"{reference}: half of it");

        Assert.Equal(1, await _bed.Run("agent", "hand-off", reference, "--no-verify"));
        Assert.Contains("is open in", _bed.Out.ToString()); // the user still works in that branch
        Assert.Empty(_jobs);

        await GitOk(Repository, "switch", "main");
        Assert.Equal(0, await _bed.Run("agent", "hand-off", reference, "--no-verify"));

        Assert.Equal(["Total build", "Total panel-security", "Total panel-hosting", "Total panel-coding", "Total complete"], _jobs);
        await GitOk(Repository, "show", "main:Half.cs");
        await GitOk(Repository, "show", "main:Total.cs");
        Assert.Equal(WorkItemStatus.Accepted, (await Feature(other)).Status);

        Assert.Equal(0, await _bed.Run("agent", "hand-off", reference, "--no-verify"));
        Assert.Contains("is complete, after 0 session(s)", _bed.Out.ToString());
    }

    [Fact]
    public async Task A_build_that_a_human_did_not_name_stays_theirs()
    {
        var total = await Approved("Total");
        await Analyze(total);
        await Do(_personId, total);
        await Do(_personId, total); // the human built it, and it waits for the review

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

        Assert.Empty(_jobs);
        Assert.Contains("Waits: " + WorkItem.RefFor(total), _bed.Out.ToString());
    }

    [Fact]
    public async Task A_question_stays_until_a_human_answers_it_and_does_not_stop_the_other_features()
    {
        var total = await Approved("Total");
        await Approved("Receipt");
        _bed.AgentSession = async (session, _) =>
        {
            if (WorkItemOf(session) != total)
                return await Session(session);
            _jobs.Add("Total asked");
            Ok(await Send(await AgentOf(session), new LeaveForHumanCommand(total, "Which tax applies?", NeedsAnswer: true)));
            return 0;
        };

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.Contains("Which tax applies?", _bed.Out.ToString());
        Assert.Contains("Receipt complete", _jobs);
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.Single(_jobs, "Total asked"); // a new start does not forget it
        Assert.Equal(1, await _bed.Run("agent", "hand-off", WorkItem.RefFor(total), "--no-verify"));
        Assert.Contains("Answer it first", _bed.Out.ToString());

        Ok(await Send(_personId, new AddCommentCommand(total, "24 percent.")));
        _bed.AgentSession = (session, _) => Session(session);
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.Equal("Total complete", _jobs[^1]);
    }

    [Fact]
    public async Task A_feature_that_fails_two_times_is_left_and_the_others_go_on()
    {
        var total = await Approved("Total");
        await Approved("Receipt");
        _bed.AgentSession = async (session, _) =>
        {
            if (WorkItemOf(session) != total)
                return await Session(session);
            _jobs.Add("Total failed");
            return 1;
        };
        _bed.Waiter = (_, _) => throw new InvalidOperationException("Nothing to wait for.");

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

        Assert.Equal(2, _jobs.Count(j => j == "Total failed"));
        Assert.Contains("Receipt complete", _jobs);
        Assert.Equal(HandOffState.WaitsForHuman, (await Feature(total)).State);

        // A named feature that fails stops the run.
        Assert.Equal(1, await _bed.Run("agent", "hand-off", WorkItem.RefFor(total), "--no-verify"));
        Assert.Equal(4, _jobs.Count(j => j == "Total failed"));
    }

    [Fact]
    public async Task A_limit_of_the_AI_plan_or_a_failure_of_everything_waits_and_blames_no_feature()
    {
        var total = await Approved("Total");
        var receipt = await Approved("Receipt");
        var sessions = 0;
        _bed.AgentSession = async (session, _) =>
        {
            if (++sessions > 5)
                return await Session(session);
            Directory.CreateDirectory(Path.GetDirectoryName(session.LogPath)!);
            await File.WriteAllTextAsync(session.LogPath, sessions <= 3 ? "Claude usage limit reached. It resets at 5pm." : "Could not connect.", Ct);
            return 1;
        };
        var waits = new List<double>();
        _bed.Waiter = (time, _) =>
        {
            waits.Add(time.TotalMinutes);
            return Task.CompletedTask;
        };

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

        Assert.Equal([15, 15, 15, 15], waits); // three times the limit, then two features that failed one after another
        Assert.Contains("The AI service reports a limit", _bed.Out.ToString());
        foreach (var id in new[] { total, receipt })
            Assert.Equal(WorkItemStatus.Completed, (await Feature(id)).Status);
    }

    [Fact]
    public async Task With_completion_off_the_next_features_go_on_and_each_result_merges_after_its_approval_in_order()
    {
        await Set(SettingKeys.AgentsCompleteFeature, "false");
        var total = await Approved("Total");
        var receipt = await Approved("Receipt");
        await Analyze(receipt, total);
        await Commit(Repository, "notes.txt", "Notes");
        var main = await GitOk(Repository, "rev-parse", "main");

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.DoesNotContain("Total complete", _jobs);
        Assert.Contains("Receipt panel-coding", _jobs);
        Assert.Equal(main, await GitOk(Repository, "rev-parse", "main"));
        await GitOk(Repository, "show", $"{Branch}:Total.cs");
        await GitOk(Repository, "show", $"{Branch}:Receipt.cs");
        Assert.Contains("It waits for your approval", _bed.Out.ToString());

        // The later one is approved first: its branch holds the code of the other one, so it waits.
        Ok(await Send(_personId, new ApproveResultCommand(receipt)));
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.Equal(WorkItemStatus.Completed, (await Feature(receipt)).Status);
        Assert.Contains("approve that one first", _bed.Out.ToString());
        Assert.Equal(main, await GitOk(Repository, "rev-parse", "main"));

        // Main is open with changes that are not committed: nothing touches it.
        Ok(await Send(_personId, new ApproveResultCommand(total)));
        var notes = Path.Combine(Repository, "notes.txt");
        await File.WriteAllTextAsync(notes, "More.", Ct);
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.Contains("with changes that are not committed", _bed.Out.ToString());
        Assert.Equal(main, await GitOk(Repository, "rev-parse", "main"));
        Assert.Equal("More.", await File.ReadAllTextAsync(notes, Ct));

        await File.WriteAllTextAsync(notes, "text", Ct);
        _bed.AgentSession = (_, _) => throw new InvalidOperationException("No session should start.");
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        await GitOk(Repository, "show", "main:Total.cs");
        await GitOk(Repository, "show", "main:Receipt.cs");
        Assert.Equal(await GitOk(Repository, "rev-parse", "main^{tree}"), await GitOk(Repository, "rev-parse", Branch + "^{tree}"));
        Assert.Equal(Branch, (await GitOk(Repository, "branch", "--list", "fdd/*", "--format=%(refname:short)")).Trim());
    }

    [Fact]
    public async Task A_result_that_a_human_sends_back_is_built_again_and_merges_without_the_features_after_it()
    {
        await Set(SettingKeys.AgentsCompleteFeature, "false");
        var total = await Approved("Total");
        await Approved("Receipt");
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

        Ok(await Send(_personId, new ReturnToBuildCommand(total, "Round it up.")));
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.Equal(2, _jobs.Count(j => j == "Total build"));
        Ok(await Send(_personId, new ApproveResultCommand(total)));
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

        await GitOk(Repository, "show", "main:Total.cs");
        Assert.NotEqual(0, (await Git.Run(Repository, "show", "main:Receipt.cs")).ExitCode);
        await GitOk(Repository, "show", $"{Branch}:Receipt.cs");
    }

    [Fact]
    public async Task Built_code_that_conflicts_with_the_features_before_it_goes_back_to_build()
    {
        await Set(SettingKeys.AgentsCompleteFeature, "false");
        await Approved("Total");
        var receipt = await Approved("Receipt");
        // Somebody began the receipt before Total was there, with the same file.
        var branch = SessionRunner.BranchOf(WorkItem.RefFor(receipt));
        await GitOk(Repository, "switch", "-c", branch);
        await Commit(Repository, "Total.cs", "Half", "other");
        await GitOk(Repository, "switch", "main");
        var builds = 0;
        _bed.AgentSession = async (session, _) =>
        {
            var exit = await Session(session);
            if (_jobs[^1] == "Receipt build" && ++builds == 2)
                await GitOk(session.WorkingDirectory, "merge", "-X", "theirs", "--no-edit", Branch);
            return exit;
        };

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

        Assert.Equal(2, builds);
        Assert.Equal(HandOffState.WaitsForApproval, (await Feature(receipt)).State);
        await GitOk(Repository, "show", $"{Branch}:Receipt.cs");
        Assert.Contains("back to build. The code conflicts with fdd/hand-off in: Total.cs", _bed.Out.ToString());
    }

    [Fact]
    public async Task A_later_feature_waits_for_the_approval_of_the_earlier_one_whatever_the_commit_messages_say()
    {
        await Set(SettingKeys.AgentsCompleteFeature, "false");
        var hook = Path.Combine(Repository, ".git", "hooks", "prepare-commit-msg");
        await File.WriteAllTextAsync(hook, "#!/bin/sh\n{ printf '[SHOP] '; cat \"$1\"; } > \"$1.new\" && mv \"$1.new\" \"$1\"\n", Ct);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await Approved("Total");
        var receipt = await Approved("Receipt");
        await Run();
        Assert.StartsWith("[SHOP] FDD-", await GitOk(Repository, "log", "-1", "--no-merges", "--format=%s", Branch));

        Ok(await Send(_personId, new ApproveResultCommand(receipt)));
        await Run();

        Assert.Equal(WorkItemStatus.Completed, (await Feature(receipt)).Status);
        Assert.False(await OnMain("Total.cs"));
        Assert.False(await OnMain("Receipt.cs"));
    }

    [Fact]
    public async Task Code_that_nobody_reviewed_goes_back_to_build_and_the_last_session_cannot_add_any()
    {
        await Set(SettingKeys.AgentsCompleteFeature, "false");
        var total = await Approved("Total");
        await Run();
        var branch = SessionRunner.BranchOf(WorkItem.RefFor(total));
        await GitOk(Repository, "switch", branch);
        await Commit(Repository, "Late.cs", "After the review");
        await GitOk(Repository, "switch", "main");
        Ok(await Send(_personId, new ApproveResultCommand(total)));

        await Run();
        Assert.Contains("changed after its review", _bed.Out.ToString());
        Assert.False(await OnMain("Late.cs"));
        Assert.Equal(HandOffState.WaitsForApproval, (await Feature(total)).State); // built and reviewed again: the approval is gone

        var refused = false;
        _bed.AgentSession = async (session, _) =>
        {
            await File.WriteAllTextAsync(Path.Combine(session.WorkingDirectory, "Sneaky.cs"), "x", Ct);
            await SessionGit(session, "add", "Sneaky.cs");
            var (code, output) = await SessionGit(session, "commit", "-m", "Quick fix");
            refused = code != 0 && output.Contains("this code was reviewed");
            await SessionGit(session, "rm", "-f", "Sneaky.cs");
            return await Session(session);
        };
        Ok(await Send(_personId, new ApproveResultCommand(total)));
        await Run();
        Assert.True(refused);
        Assert.True(await OnMain("Late.cs"));
        Assert.False(await OnMain("Sneaky.cs"));
    }

    [Fact]
    public async Task Files_that_a_build_session_forgot_to_commit_are_reviewed_and_merged()
    {
        await Approved("Total");
        var seen = false;
        _bed.AgentSession = async (session, _) =>
        {
            var exit = await Session(session);
            if (_jobs[^1] == "Total build")
                await File.WriteAllTextAsync(Path.Combine(session.WorkingDirectory, "Forgotten.cs"), "x", Ct);
            if (_jobs[^1] == "Total panel-security")
            {
                seen = (await GitOk(session.WorkingDirectory, "ls-files")).Contains("Forgotten.cs");
                await File.WriteAllTextAsync(Path.Combine(session.WorkingDirectory, "test-output.txt"), "x", Ct);
            }
            return exit;
        };

        await Run();

        Assert.True(seen);
        Assert.True(await OnMain("Forgotten.cs"));
        Assert.False(await OnMain("test-output.txt"));
    }

    [Fact]
    public async Task A_commit_that_the_user_takes_out_of_main_does_not_come_back()
    {
        await Run();
        await Commit(Repository, "secret.txt", "By mistake");
        await Run(); // the shared branch follows
        await GitOk(Repository, "show", $"{Branch}:secret.txt");
        await GitOk(Repository, "reset", "--hard", "HEAD~1");
        await Approved("Total");

        await Run();

        Assert.Contains("starts again from it", _bed.Out.ToString());
        Assert.True(await OnMain("Total.cs"));
        Assert.False(await OnMain("secret.txt"));
    }

    [Fact]
    public async Task The_code_of_a_cancelled_feature_stops_new_work_until_a_human_takes_it_out()
    {
        await Set(SettingKeys.AgentsCompleteFeature, "false");
        var total = await Approved("Total");
        await Run();
        Ok(await Send(_personId, new Fdd.Core.Features.WorkItems.Commands.CancelWorkItem.CancelWorkItemCommand(total, "Not needed.")));
        await Set(SettingKeys.AgentsCompleteFeature, "true");
        await Approved("Refund");

        Assert.Equal(1, await _bed.Run("agent", "hand-off", "--no-verify", "--once"));
        Assert.Contains("git revert -m 1", _bed.Out.ToString());
        Assert.DoesNotContain("Refund analyze", _jobs);

        await GitOk(Repository, "switch", Branch);
        await GitOk(Repository, "revert", "--no-edit", "-m", "1", "HEAD");
        await GitOk(Repository, "switch", "main");
        await Run();
        Assert.True(await OnMain("Refund.cs"));
        Assert.False(await OnMain("Total.cs"));
    }

    [Fact]
    public async Task A_check_that_failed_one_time_is_tried_again()
    {
        var checks = 0;
        _bed.AgentSession = (session, _) => session.Command[0] == "check" ? Task.FromResult<int?>(++checks == 2 ? 1 : 0) : Session(session);
        using var stop = new CancellationTokenSource();
        _bed.Stop = stop.Token;
        var waits = 0;
        _bed.Waiter = async (_, ct) =>
        {
            waits++;
            if (waits == 1)
            {
                await Commit(Repository, "human.txt", "Work");
                await Approved("Total");
            }
            if (_jobs.Contains("Total complete") || waits > 40)
                await stop.CancelAsync();
            ct.ThrowIfCancellationRequested();
        };

        Assert.Equal(0, await _bed.Run("agent", "hand-off", "--verify", "check"));

        Assert.InRange(waits, 15, 20); // one minute each
        Assert.True(await OnMain("Total.cs"));
    }

    [Fact]
    public async Task Sessions_that_do_nothing_pause_the_run_and_blame_no_feature()
    {
        var ids = new[] { await Approved("Total"), await Approved("Receipt"), await Approved("Refund") };
        var sessions = 0;
        _bed.AgentSession = (_, _) =>
        {
            sessions++;
            return Task.FromResult<int?>(0);
        };
        _bed.Waiter = (_, _) => Task.CompletedTask;

        Assert.Equal(1, await _bed.Run("agent", "hand-off", "--no-verify", "--once"));

        Assert.Equal(14, sessions); // two for each pause, then it stops
        foreach (var id in ids)
            Assert.Equal(HandOffState.Ready, (await Feature(id)).State);
    }

    [Fact]
    public async Task A_log_that_only_talks_about_limits_is_a_failure()
    {
        var total = await Approved("Total");
        _bed.AgentSession = async (session, _) =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(session.LogPath)!);
            await File.WriteAllTextAsync(session.LogPath, "The test of the rate limit middleware still fails: too many requests.", Ct);
            return 1;
        };
        _bed.Waiter = (_, _) => throw new InvalidOperationException("Nothing to wait for.");

        await Run();

        Assert.Equal(HandOffState.WaitsForHuman, (await Feature(total)).State);
    }

    [Fact]
    public async Task Folders_that_are_left_or_deleted_do_not_stop_the_run()
    {
        var total = await Approved("Total");
        foreach (var name in new[] { "verify", WorkItem.RefFor(total).ToLowerInvariant() })
        {
            Directory.CreateDirectory(Path.Combine(AgentsDirectory, name));
            await File.WriteAllTextAsync(Path.Combine(AgentsDirectory, name, "left.txt"), "x", Ct);
        }
        await GitOk(Repository, "worktree", "add", "--detach", Path.Combine(AgentsDirectory, "vision"), "main");
        CliTestBed.DeleteFolder(Path.Combine(AgentsDirectory, "vision"));

        Assert.Equal(0, await _bed.Run("agent", "hand-off", "--verify", "check", "--once"));

        Assert.True(await OnMain("Total.cs"));
        Assert.Single(Directory.GetDirectories(AgentsDirectory, "*-left-*"));
    }

    [Fact]
    public async Task Other_repositories_work_in_a_session_and_the_stash_of_the_user_is_safe()
    {
        await Approved("Total");
        await Commit(Repository, "notes.txt", "Notes");
        await File.WriteAllTextAsync(Path.Combine(Repository, "notes.txt"), "changed", Ct);
        await GitOk(Repository, "stash");
        var other = Repository + "-other";
        var tried = false;
        _bed.AgentSession = async (session, _) =>
        {
            if (!tried)
            {
                tried = true;
                foreach (var line in new[] { $"init -b main {other}", $"-C {other} -c user.name=A -c user.email=a@example.test commit --allow-empty -m First", $"-C {other} tag v1", $"clone {other} {other}/clone" })
                {
                    var (code, output) = await SessionGit(session, line.Split(' '));
                    Assert.True(code == 0, line + ": " + output);
                }
                await SessionGit(session, "stash", "drop");
            }
            return await Session(session);
        };
        try
        {
            await Run();
            Assert.True(tried);
            Assert.NotEqual("", await GitOk(Repository, "stash", "list"));
        }
        finally
        {
            CliTestBed.DeleteFolder(other);
        }
    }

    [Fact]
    public async Task An_agent_run_does_not_start_beside_a_hand_off()
    {
        await Approved("Total");
        var tried = false;
        _bed.AgentSession = async (session, _) =>
        {
            if (!tried)
            {
                tried = true;
                Assert.Equal(1, await _bed.Run("agent", "run"));
                Assert.Contains("works in this repository already", _bed.Error.ToString());
            }
            return await Session(session);
        };
        await Run();
        Assert.True(tried);
    }

    [Fact]
    public async Task With_feature_branches_off_each_feature_keeps_its_branch_and_main_does_not_move()
    {
        await Set(SettingKeys.FeatureBranches, "false");
        var total = await Approved("Total");
        await Approved("Receipt");
        var main = await GitOk(Repository, "rev-parse", "main");

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

        Assert.Equal(main, await GitOk(Repository, "rev-parse", "main"));
        await GitOk(Repository, "show", $"{Branch}:Receipt.cs");
        await GitOk(Repository, "show", $"{SessionRunner.BranchOf(WorkItem.RefFor(total))}:Total.cs");
        Assert.Contains("You merge it into main", _bed.Out.ToString());
    }

    [Fact]
    public async Task The_base_stays_the_one_of_the_first_start()
    {
        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        await GitOk(Repository, "switch", "-c", "experiment");
        await Commit(Repository, "experiment.txt", "Experiment");
        await Approved("Total");

        Assert.Equal(1, await _bed.Run("agent", "hand-off", "--no-verify", "--once", "--base", "experiment"));
        Assert.Contains("was made from main, not from experiment", _bed.Out.ToString());

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        await GitOk(Repository, "show", "main:Total.cs");
        Assert.NotEqual(0, (await Git.Run(Repository, "show", "main:experiment.txt")).ExitCode);
    }

    [Fact]
    public async Task A_feature_waits_when_the_code_that_it_needs_is_not_in_this_repository()
    {
        var total = await Approved("Total");
        var receipt = await Approved("Receipt");
        await Analyze(receipt, total);
        _bed.AgentSession = (session, _) => Session(session, commit: WorkItemOf(session) != total); // Total was built somewhere else

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
        Assert.Contains("Total complete", _jobs);
        Assert.DoesNotContain("Receipt design", _jobs);
        await Commit(Repository, "docs/total.md", $"{WorkItem.RefFor(total)}: Notes"); // a document is not the code
        await Run();
        Assert.DoesNotContain("Receipt design", _jobs);
        Assert.Contains($"it needs the code of {WorkItem.RefFor(total)}", _bed.Out.ToString());

        Assert.Equal(0, await _bed.Run("agent", "hand-off", "--no-verify", "--once", "--allow-missing-code"));
        Assert.Contains("Receipt complete", _jobs);
    }

    [Fact]
    public async Task An_agent_session_changes_no_other_branch_and_pushes_nothing_and_the_hooks_of_the_project_still_run()
    {
        await Approved("Total");
        var hook = Path.Combine(Repository, ".git", "hooks", "pre-commit");
        await File.WriteAllTextAsync(hook, "#!/bin/sh\necho ran >> \"$(git rev-parse --git-common-dir)/hook-ran\"\n", Ct);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var remote = Repository + "-remote.git";
        await GitOk(Repository, "init", "--bare", remote);
        await GitOk(Repository, "remote", "add", "origin", remote);
        var main = await GitOk(Repository, "rev-parse", "main");
        var tried = false;
        _bed.AgentSession = async (session, _) =>
        {
            var exit = await Session(session);
            if (tried || !_jobs[^1].EndsWith(" build", StringComparison.Ordinal))
                return exit;
            tried = true;
            foreach (var command in new[] { "update-ref refs/heads/main HEAD", "tag v1", "branch mine", "switch -c other", "push origin HEAD:main" })
            {
                var (code, output) = await SessionGit(session, command.Split(' '));
                Assert.True(code != 0, command);
                Assert.Contains("fdd: an agent session", output);
            }
            Assert.Equal(main, await GitOk(Repository, "rev-parse", "main"));
            return exit;
        };
        try
        {
            Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);
            Assert.True(tried);
            Assert.True(File.Exists(Path.Combine(Repository, ".git", "hook-ran")));
            Assert.Equal("", await GitOk(remote, "branch", "--list"));
        }
        finally
        {
            CliTestBed.DeleteFolder(remote);
        }
    }

    [Fact]
    public async Task A_feature_that_the_user_names_while_a_hand_off_runs_is_next_in_it()
    {
        await Approved("Total");
        await Approved("Receipt");
        var refund = await Approved("Refund");
        var named = false;
        _bed.AgentSession = async (session, _) =>
        {
            var exit = await Session(session);
            if (!named)
            {
                named = true;
                Assert.Equal(0, await _bed.Run("agent", "hand-off", WorkItem.RefFor(refund), "--no-verify"));
                Assert.Contains("It takes " + WorkItem.RefFor(refund), _bed.Out.ToString());
                Assert.Equal(1, await _bed.Run("agent", "hand-off", "--no-verify", "--once"));
                Assert.Contains("fdd agent hand-off works in this repository already", _bed.Error.ToString());
                Assert.Equal(1, await _bed.Run("agent", "loop", "--no-verify"));
            }
            return exit;
        };

        Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

        Assert.Equal(["Total analyze", "Refund analyze"], _jobs.Take(2));
        Assert.True(_jobs.IndexOf("Refund complete") < _jobs.IndexOf("Total complete"));
    }

    [Fact]
    public async Task It_uses_the_checks_of_the_project_and_pauses_when_enough_features_wait_for_approval()
    {
        await Set(SettingKeys.TestCommand, "check all");
        await Set(SettingKeys.StyleCommand, "style");
        await Set(SettingKeys.AgentsCompleteFeature, "false");
        await Set(SettingKeys.AgentsPauseWhenWaiting, "1");
        await Approved("Total");
        await Approved("Receipt");

        Assert.Equal(0, await _bed.Run("agent", "hand-off", "--once"));

        Assert.Equal(["verify", "style"], _jobs.Take(2));
        Assert.DoesNotContain("Receipt analyze", _jobs);
        Assert.Contains("Checks: check all; style.", _bed.Out.ToString());
    }

    [Fact]
    public async Task It_does_not_start_without_tests_for_a_draft_or_when_main_conflicts()
    {
        _bed.AgentSession = (_, _) => throw new InvalidOperationException("No session should start.");
        Assert.Equal(2, await _bed.Run("agent", "hand-off"));
        Assert.Contains("--verify", _bed.Error.ToString());
        Assert.Contains("checks.test", _bed.Error.ToString());
        Assert.Equal(2, await _bed.Run("agent", "run", "FDD-1a2b3c4d")); // only a hand-off names a feature

        var draft = (await Send(_personId, new CreateFeatureCommand("Later", ""))).Value;
        Assert.Equal(1, await _bed.Run("agent", "hand-off", WorkItem.RefFor(draft), "--no-verify"));
        Assert.Contains("not approved yet", _bed.Out.ToString());

        await GitOk(Repository, "switch", "-c", Branch);
        await Commit(Repository, "same.txt", "One", "one");
        Assert.Equal(1, await _bed.Run("agent", "hand-off", "--no-verify", "--once"));
        Assert.Contains("fdd/hand-off is checked out", _bed.Out.ToString());
        await GitOk(Repository, "switch", "main");
        await Commit(Repository, "same.txt", "Two", "two");
        Assert.Equal(1, await _bed.Run("agent", "hand-off", "--no-verify", "--once"));
        Assert.Contains("main conflicts with fdd/hand-off in: same.txt", _bed.Out.ToString());
    }

    // ---- The stand-in agent ----

    private async Task<int?> Session(AgentSession session, bool commit = true)
    {
        if (session.Command[0] is "check" or "style")
        {
            _jobs.Add(session.Command[0] == "check" ? "verify" : "style");
            return 0;
        }
        var id = WorkItemOf(session);
        var job = await Do(await AgentOf(session), id);
        _jobs.Add($"{_titles[id]} {job}");
        if (job == "build" && commit)
        {
            await File.AppendAllTextAsync(Path.Combine(session.WorkingDirectory, $"{_titles[id]}.cs"), "text", Ct);
            foreach (var args in new[] { ["add", $"{_titles[id]}.cs"], new[] { "commit", "-m", $"{WorkItem.RefFor(id)}: {_titles[id]}" } })
            {
                var (code, output) = await SessionGit(session, args);
                Assert.True(code == 0, output);
            }
        }
        return 0;
    }

    /// <summary>Git as the agent runs it: with the variables of its session.</summary>
    private static async Task<(int Code, string Output)> SessionGit(AgentSession session, params string[] args)
    {
        var start = new System.Diagnostics.ProcessStartInfo("git", args)
        {
            WorkingDirectory = session.WorkingDirectory, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var (name, value) in session.Environment!)
            start.Environment[name] = value;
        using var git = System.Diagnostics.Process.Start(start)!;
        var output = git.StandardOutput.ReadToEndAsync(Ct);
        var errors = await git.StandardError.ReadToEndAsync(Ct);
        await git.WaitForExitAsync(Ct);
        return (git.ExitCode, await output + errors);
    }

    /// <summary>Does the waiting job in the record only. Returns the job.</summary>
    private async Task<string> Do(Guid person, Guid id)
    {
        var claimed = await Send(person, new ClaimJobCommand(id));
        Ok(claimed);
        var job = claimed.Value.Job;
        if (job is "analyze" or "design" or "build")
            Ok(await Send(person, new RecordHandoffCommand(id, job, Handoff)));
        switch (job)
        {
            case "analyze":
                Ok(await Send(person, Analysis(id)));
                break;
            case "design":
                Ok(await Send(person, new SaveDesignCommand(id, "Approach.", ["Write it"], null)));
                break;
            case "build":
                foreach (var task in (await Query(new GetBuildQuery(id))).Value.Tasks)
                    Ok(await Send(person, new UpdateTaskCommand(id, task.Id, WorkItemTaskStatus.Done)));
                Ok(await Send(person, new SubmitForReviewCommand(id, "Done.", "None.", FeatureFile: $"# {_titles[id]}")));
                break;
            case "complete":
                Ok(await Send(person, new ConfirmCompletionCommand(id, "# Final")));
                break;
            default:
                Ok(await Send(person, new RecordPanelVerdictCommand(id, WorkItem.ExpertOfJob(job)!, PanelOutcome.Clear, "Checked the change: nothing to fix.")));
                break;
        }
        return job;
    }

    private SaveAnalysisCommand Analysis(Guid id, params Guid[] dependsOn) =>
        new(id, [new RequirementInput(RequirementKind.Functional, "X.")], _class, [_class], [],
            dependsOn.Select(d => new DependencyInput(d, "Uses its code.")).ToList(), Difficulty.Low, 0.1, "Reasons.");

    private async Task Analyze(Guid id, params Guid[] dependsOn)
    {
        Ok(await Send(_personId, new ClaimJobCommand(id)));
        Ok(await Send(_personId, Analysis(id, dependsOn)));
    }

    /// <summary>The work item of the session. Its prompt also says that it is a hand-off.</summary>
    private static Guid WorkItemOf(AgentSession session)
    {
        var words = session.Command.Single(a => a.StartsWith("/agent-work ", StringComparison.Ordinal)).Split(' ');
        Assert.Equal("hand-off", words[2]);
        return Guid.Parse(words[1]);
    }

    private static async Task<Guid> AgentOf(AgentSession session)
    {
        var config = JsonNode.Parse(await File.ReadAllTextAsync(session.Command.Single(a => a.EndsWith(".json", StringComparison.Ordinal)), Ct));
        var args = config!["mcpServers"]!["fdd"]!["args"]!.AsArray().Select(a => a!.GetValue<string>()).ToList();
        return Guid.Parse(args[args.IndexOf("--person") + 1]);
    }

    // ---- Helpers ----

    private async Task<Guid> Approved(string title)
    {
        var id = (await Send(_personId, new CreateFeatureCommand(title, ""))).Value;
        _titles[id] = title;
        Ok(await Send(_personId, new SaveDraftCommand(id, $"# {title}")));
        Ok(await Send(_personId, new SubmitFeatureCommand(id, []))); // solo: approved at once
        return id;
    }

    private async Task Run() => Assert.True(await _bed.Run("agent", "hand-off", "--no-verify", "--once") == 0, _bed.Out.ToString() + _bed.Error);

    private async Task<bool> OnMain(string file) => (await Git.Run(Repository, "show", $"main:{file}")).ExitCode == 0;

    private async Task Set(string key, string value) => Ok(await Send(_personId, new ChangeSettingCommand(key, value)));

    private async Task<HandOffFeature> Feature(Guid id) => (await Query(new GetHandOffQuery(id.ToString()))).Value.Features.Single();

    private static async Task Commit(string folder, string file, string message, string content = "text")
    {
        await File.WriteAllTextAsync(Path.Combine(folder, file), content, Ct);
        await GitOk(folder, "add", file);
        await GitOk(folder, "commit", "-m", message);
    }

    private static void Ok(Result result) => Assert.True(result.IsSuccess, result.IsSuccess ? "" : result.Error!.Message);

    private async Task<TResult> Send<TResult>(Guid person, ICommand<TResult> command) where TResult : Result, IFailable<TResult>
    {
        await using var services = CliServices.For(_database, _projectId, person);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, Ct);
    }

    private async Task<TResult> Query<TResult>(IQuery<TResult> query)
    {
        await using var services = CliServices.For(_database, _projectId, _personId);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(query, Ct);
    }

    private static async Task<string> GitOk(string directory, params string[] args)
    {
        var (code, output) = await Git.Run(directory, args);
        Assert.True(code == 0, $"git {string.Join(' ', args)}: {output}");
        return output;
    }
}
