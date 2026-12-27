using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Build.Commands.SubmitForReview;
using Fdd.Core.Features.Build.Commands.UpdateTask;
using Fdd.Core.Features.Build.Queries.GetBuild;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.HandOff.Commands.ApproveResult;
using Fdd.Core.Features.HandOff.Commands.GiveToAgents;
using Fdd.Core.Features.HandOff.Commands.LeaveForHuman;
using Fdd.Core.Features.HandOff.Queries.GetHandOff;
using Fdd.Core.Features.Review.Commands.ConfirmCompletion;
using Fdd.Core.Features.Review.Commands.ReturnToBuild;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;
using Fdd.Core.Features.WorkItems.Commands.RecordHandoff;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.CancelWorkItem;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.ReleaseJob;
using Fdd.Core.Features.WorkItems.Commands.RequestClarification;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.FindNextJob;
using Fdd.Core.Settings;
using Fdd.Core.Tests.Features.Panel;

namespace Fdd.Core.Tests.Features.HandOff;

/// <summary>Which approved features agents take and finish, and what each other feature waits for.</summary>
public sealed class HandOffTests : IAsyncLifetime
{
    private CoreTestHost _host = null!;
    private Guid _owner, _agent, _class;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", [.. BuiltInRoles.All.Select(r => r.Name)]);
        _agent = await _host.AddAgent("Agent One", BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "true"));
        _class = (await _host.Send(new CreateClassCommand("Sale", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Only_approved_features_are_taken_and_a_named_one_says_why_it_is_not()
    {
        var approved = await Approved("Total");
        var draft = (await _host.Send(new CreateFeatureCommand("Receipt", ""))).Value;

        Assert.Equal([approved], await Jobs());
        Assert.Equal((approved, HandOffState.Ready, WorkItem.AnalyzeJob), Only(await View()));
        var named = Assert.Single((await View(draft.ToString())).Features);
        Assert.Equal(HandOffState.NotApproved, named.State);
        Assert.Contains("not approved yet", named.Reason);

        Assert.Equal(approved, Assert.Single((await View(WorkItem.RefFor(approved).ToLowerInvariant())).Features).Id);
        Assert.Equal(ErrorKind.NotFound, (await _host.Query(new GetHandOffQuery("FDD-00000000"))).Error?.Kind);
        Assert.Empty((await _host.Query(new FindNextJobQuery(HandOff: true))).Jobs); // a human gets no job of a hand-off
    }

    [Fact]
    public async Task A_feature_waits_for_the_ones_it_builds_on_but_not_for_a_cancelled_one()
    {
        var first = await Approved("Total");
        var second = await Approved("Receipt");
        await Analyze(second, first);

        Assert.Equal([first], await Jobs());
        var waiting = (await View()).Features.Single(f => f.Id == second);
        Assert.Equal(HandOffState.WaitsForFeature, waiting.State);
        Assert.Contains(WorkItem.RefFor(first), waiting.Reason);
        Assert.Empty(await Jobs(second)); // also when the user names it

        _host.ActAs(_owner);
        Ok(await _host.Send(new CancelWorkItemCommand(first, "Not needed.")));
        Assert.Equal([second], await Jobs());
    }

    [Fact]
    public async Task A_build_that_a_human_holds_is_taken_only_when_the_human_gives_it_away()
    {
        var id = await Approved("Total");
        await Analyze(id);
        await Design(id);
        _host.ActAs(_owner);
        Ok(await _host.Send(new ClaimJobCommand(id)));

        Assert.Equal(HandOffState.AtWork, Assert.Single((await View()).Features).State);
        Assert.Empty(await Jobs(id)); // the human works on it now

        _host.Clock.Now += TimeSpan.FromDays(1); // the claim expired, but the human did not give the build away
        Assert.Empty(await Jobs());
        Assert.Contains("a human builds it", Assert.Single((await View()).Features).Reason);
        Assert.Empty(await Jobs(id));
        _host.ActAs(_agent);
        Assert.Contains("/hand-off", (await _host.Send(new ClaimJobCommand(id))).Error!.Message); // also not directly

        _host.ActAs(_owner);
        Ok(await _host.Send(new ReleaseJobCommand(id)));
        Assert.Equal([id], await Jobs());
    }

    [Fact]
    public async Task Code_that_a_human_built_is_completed_by_an_agent_only_when_the_human_gives_it_away()
    {
        var id = await Approved("Total");
        await Analyze(id);
        await Design(id);
        _host.ActAs(_owner);
        Ok(await _host.Send(new ClaimJobCommand(id)));
        foreach (var task in (await _host.Query(new GetBuildQuery(id))).Value.Tasks)
            Ok(await _host.Send(new UpdateTaskCommand(id, task.Id, WorkItemTaskStatus.Done)));
        Ok(await _host.Send(new SubmitForReviewCommand(id, "Done.", "None.")));
        Assert.Equal(PanelStep.Passed, (await _host.RunPanel(_agent, id)).Step);

        Assert.Empty(await Jobs());
        Assert.Contains("a human builds it", Assert.Single((await View()).Features).Reason);
        Assert.Empty(await Jobs(id));

        // Also when a review sends it back, it stays with the human, until they give it to agents.
        _host.ActAs(_owner);
        Ok(await _host.Send(new ReturnToBuildCommand(id, "The tests fail.")));
        Assert.Empty(await Jobs());
        _host.ActAs(_agent);
        Assert.Empty((await _host.Query(new FindNextJobQuery())).Jobs); // fdd agent run neither
        Assert.False((await _host.Send(new GiveToAgentsCommand(id))).IsSuccess); // an agent does not take it by itself
        _host.ActAs(_owner);
        Ok(await _host.Send(new GiveToAgentsCommand(id)));
        Assert.Equal([id], await Jobs());

        // The human takes it back.
        _host.ActAs(_owner);
        Ok(await _host.Send(new ClaimJobCommand(id)));
        _host.Clock.Now += TimeSpan.FromDays(1);
        Assert.Empty(await Jobs());
    }

    [Fact]
    public async Task A_question_of_an_agent_stays_until_a_human_answers_and_a_failure_until_a_human_acts()
    {
        var id = await Approved("Total");
        _host.ActAs(_agent);
        Ok(await _host.Send(new ClaimJobCommand(id)));
        Ok(await _host.Send(new LeaveForHumanCommand(id, "Which tax applies?", NeedsAnswer: true)));

        Assert.Empty(await Jobs());
        Assert.Empty(await Jobs(id)); // also when the user names it
        Assert.Contains("an agent asks: Which tax applies?", Assert.Single((await View()).Features).Reason);
        Assert.Contains((await _host.Query(new ListSessionStartQuery())).HumanReviewNeeded ?? [], w => w.Note!.Contains("Which tax applies?"));
        Assert.Contains("Answer it first", (await _host.Send(new GiveToAgentsCommand(id))).Error!.Message);
        _host.ActAs(_agent);
        Ok(await _host.Send(new AddCommentCommand(id, "Still open."))); // an agent does not answer itself
        Assert.False((await _host.Send(new ClaimJobCommand(id))).IsSuccess);
        Assert.Empty(await Jobs());

        _host.ActAs(_owner);
        Ok(await _host.Send(new AddCommentCommand(id, "24 percent.")));
        Assert.Equal([id], await Jobs());

        _host.ActAs(_agent);
        Ok(await _host.Send(new LeaveForHumanCommand(id, "Two sessions failed.", NeedsAnswer: false)));
        Assert.Contains("agents left it", Assert.Single((await View()).Features).Reason);
        Ok(await _host.Send(new GiveToAgentsCommand(id)));
        Assert.Equal([id], await Jobs());
        Assert.False((await _host.Send(new LeaveForHumanCommand(id, "I leave it.", NeedsAnswer: false))).IsSuccess); // only agents leave work
    }

    [Fact]
    public async Task A_result_can_be_sent_back_as_often_as_the_human_wants()
    {
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "false"));
        var id = await Approved("Total");
        await Analyze(id);
        await Design(id);
        for (var i = 0; i < 5; i++)
        {
            await BuildAsAgent(id, "# Total");
            Assert.Equal(PanelStep.Passed, (await _host.RunPanel(_agent, id)).Step);
            _host.Clock.Now += TimeSpan.FromMinutes(30);
            _host.ActAs(_owner);
            Ok(await _host.Send(new ReturnToBuildCommand(id, "Once more.")));
            Assert.Equal([id], await Jobs());
            _host.Clock.Now += TimeSpan.FromMinutes(30);
        }
    }

    [Fact]
    public async Task What_a_human_gives_to_agents_is_next()
    {
        var first = await Approved("Total");
        _host.Clock.Now += TimeSpan.FromMinutes(1); // the older one is first
        var second = await Approved("Receipt");
        Assert.Equal([first, second], await Jobs());
        Ok(await _host.Send(new GiveToAgentsCommand(second)));
        Assert.Equal([second, first], await Jobs());
    }

    [Fact]
    public async Task With_completion_off_a_human_approves_the_result_and_the_features_that_need_it_go_on_before_that()
    {
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "false"));
        var id = await Approved("Total");
        var next = await Approved("Receipt");
        await Analyze(id);
        await Design(id);
        await Analyze(next, id);
        await BuildAsAgent(id, "# Total\n\nWith tax.\n\n## Analysis\n\nNot shown.");

        Assert.False((await _host.Send(new ApproveResultCommand(id))).IsSuccess); // not reviewed yet
        Assert.Equal(["+With tax."], (await _host.Query(new GetBuildQuery(id))).Value.ChangesSinceApproval!.Diff.Split((char)10).Where(l => l.StartsWith((char)43)));
        Assert.Equal(PanelStep.Passed, (await _host.RunPanel(_agent, id)).Step);

        var view = await View();
        Assert.Empty(view.Blockers);
        Assert.Equal(HandOffState.WaitsForApproval, view.Features.Single(f => f.Id == id).State);
        Assert.Equal([next], await Jobs()); // its code is built, so what needs it goes on
        _host.ActAs(_agent);
        Assert.False((await _host.Send(new ConfirmCompletionCommand(id, "# Total"))).IsSuccess);
        Assert.False((await _host.Send(new ApproveResultCommand(id))).IsSuccess);

        // Sent back and built again: the approval does not hold for the new code.
        _host.ActAs(_owner);
        Ok(await _host.Send(new ApproveResultCommand(id)));
        Ok(await _host.Send(new ReturnToBuildCommand(id, "Wrong total.")));
        _host.Clock.Now += TimeSpan.FromMinutes(30);
        await BuildAsAgent(id, "# Total");
        Assert.Equal(PanelStep.Passed, (await _host.RunPanel(_agent, id)).Step);
        Assert.Equal(HandOffState.WaitsForApproval, (await View()).Features.Single(f => f.Id == id).State);

        _host.ActAs(_owner);
        Ok(await _host.Send(new ApproveResultCommand(id)));
        Assert.Equal(id, (await Jobs())[0]);
        _host.ActAs(_agent);
        Ok(await _host.Send(new ClaimJobCommand(id, WorkItem.CompleteJob)));
        Ok(await _host.Send(new ConfirmCompletionCommand(id, "# Total")));
    }

    [Fact]
    public async Task A_question_and_a_setting_leave_a_feature_for_a_human_and_the_blockers_name_the_settings()
    {
        var id = await Approved("Total");
        Assert.Empty((await View()).Blockers);
        _host.ActAs(_agent);
        Ok(await _host.Send(new ClaimJobCommand(id)));
        Ok(await _host.Send(new RequestClarificationCommand(id, "Which tax applies?", null)));
        Assert.Empty(await Jobs());
        var asked = Assert.Single((await View()).Features);
        Assert.Equal(HandOffState.WaitsForHuman, asked.State);
        Assert.Contains("/clarify-feature", asked.Reason);

        await Approved("Receipt");
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsAnalyze, "false"));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "false"));
        Assert.Empty(await Jobs());
        var view = await View();
        Assert.Contains("agents.analyze is false", view.Features.Single(f => f.Id != id).Reason);
        Assert.Equal(["agents.analyze is false"], view.Blockers);
        Assert.Contains(view.Pauses, p => p.Contains("agents.complete-feature is false"));
    }

    // ---- Steps ----

    private async Task<Guid> Approved(string title)
    {
        _host.ActAs(_owner);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        Ok(await _host.Send(new SaveDraftCommand(id, $"# {title}")));
        Ok(await _host.Send(new SubmitFeatureCommand(id, []))); // solo: approved at once
        return id;
    }

    private async Task Analyze(Guid id, params Guid[] dependsOn)
    {
        _host.ActAs(_owner);
        Ok(await _host.Send(new ClaimJobCommand(id)));
        Ok(await _host.Send(new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")], _class, [_class], [],
            dependsOn.Select(d => new DependencyInput(d, "Uses its code.")).ToList(), Difficulty.Low, 0.1, "Reasons.")));
        await Release(id);
    }

    private async Task Design(Guid id)
    {
        _host.ActAs(_owner);
        Ok(await _host.Send(new ClaimJobCommand(id)));
        Ok(await _host.Send(new SaveDesignCommand(id, "Approach.", ["Write it"], null)));
        await Release(id);
    }

    private async Task BuildAsAgent(Guid id, string file)
    {
        _host.ActAs(_agent);
        Ok(await _host.Send(new ClaimJobCommand(id)));
        foreach (var task in (await _host.Query(new GetBuildQuery(id))).Value.Tasks)
            Ok(await _host.Send(new UpdateTaskCommand(id, task.Id, WorkItemTaskStatus.Done)));
        Ok(await _host.Send(new RecordFeatureFileCommand(id, "docs/features/todo/total.md")));
        Ok(await _host.Send(new RecordHandoffCommand(id, "build", "Built as the design says. The review checks the total and the tax.")));
        Assert.Contains("featureFile", (await _host.Send(new SubmitForReviewCommand(id, "Done.", "None."))).Error!.Message);
        Ok(await _host.Send(new SubmitForReviewCommand(id, "Done.", "None.", FeatureFile: file)));
        _host.ActAs(_owner);
    }

    private async Task Release(Guid id) => await _host.Send(new ReleaseJobCommand(id)); // refused when the step released it

    private async Task<List<Guid>> Jobs(Guid? feature = null)
    {
        _host.ActAs(_agent);
        var jobs = (await _host.Query(new FindNextJobQuery(HandOff: true, Feature: feature))).Jobs.Select(j => j.WorkItemId).ToList();
        _host.ActAs(_owner);
        return jobs;
    }

    private async Task<HandOffView> View(string? feature = null)
    {
        _host.ActAs(_owner);
        return (await _host.Query(new GetHandOffQuery(feature))).Value;
    }

    private static (Guid, HandOffState, string?) Only(HandOffView view)
    {
        var feature = Assert.Single(view.Features);
        return (feature.Id, feature.State, feature.Job);
    }

    private static void Ok(Result result) => Assert.True(result.IsSuccess, result.IsSuccess ? "" : result.Error!.Message);
}
