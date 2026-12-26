using Fdd.Core.Tests.Features.Panel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.Visions.Commands.ApproveVision;
using Fdd.Core.Features.Visions.Commands.RecordVisionCheck;
using Fdd.Core.Features.Visions.Commands.SaveVision;
using Fdd.Core.Features.Visions.Commands.StartVisionRound;
using Fdd.Core.Features.Visions.Queries.GetVision;
using Fdd.Core.Features.WorkItems.Commands.CancelWorkItem;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.FindNextJob;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;

namespace Fdd.Core.Tests.Features.Visions;

/// <summary>The vision: only humans write and approve it, and agents add features only inside it.</summary>
public sealed class VisionTests : IAsyncLifetime
{
    private CoreTestHost _host = null!;
    private Guid _owner, _agent, _other;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", [.. BuiltInRoles.All.Select(r => r.Name)]);
        _agent = await _host.AddAgent("Agent One", [.. BuiltInRoles.All.Select(r => r.Name)]);
        _other = await _host.AddAgent("Agent Two", BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsAddFeature, "true"));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Only_a_human_writes_and_approves_the_vision_and_a_change_makes_it_a_draft_again()
    {
        _host.ActAs(_agent);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new SaveVisionCommand("Shop", "Sell.", ["A sale"]))).Error?.Kind);
        await Save();
        _host.ActAs(_agent);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ApproveVisionCommand())).Error?.Kind);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new StartVisionRoundCommand())).Error?.Kind); // a draft

        _host.ActAs(_owner);
        Assert.True((await _host.Send(new ApproveVisionCommand())).IsSuccess);
        await Save();
        Assert.Equal(VisionStatus.Draft, (await View()).Status);
    }

    [Fact]
    public async Task An_agent_adds_only_features_that_serve_a_criterion_and_no_more_than_the_limit()
    {
        await Approved(maxFeatures: 1);
        _host.ActAs(_agent);

        Assert.Contains("visionCriterion", (await _host.Send(new CreateFeatureCommand("Anything", ""))).Error!.Message);
        Assert.Contains("no criterion 9", (await _host.Send(new CreateFeatureCommand("Anything", "", null, 9))).Error!.Message);
        var id = (await _host.Send(new CreateFeatureCommand("Sell a product", "", null, 1))).Value;
        Assert.Contains("most features", (await _host.Send(new CreateFeatureCommand("Print a receipt", "", null, 2))).Error!.Message);

        var feature = Assert.Single((await View()).Features);
        Assert.Equal((id, 1, true), (feature.Id, feature.Criterion, feature.IsOpen));

        _host.ActAs(_owner); // a human is not limited
        Assert.True((await _host.Send(new CreateFeatureCommand("Anything", ""))).IsSuccess);
        Assert.True((await _host.Send(new CreateFeatureCommand("Print a receipt", "", null, 2))).IsSuccess);
    }

    [Fact]
    public async Task Jobs_of_the_vision_are_only_for_the_loop()
    {
        await Approved();
        _host.ActAs(_agent);
        var ofVision = await Submitted("Sell a product", 1);
        _host.ActAs(_owner);
        var other = await Submitted("Something else", null);

        // The panel decides the approval, also in solo.
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsApproveFeature, "true"));
        _host.ActAs(_other);
        Assert.Equal([other], (await _host.Query(new FindNextJobQuery())).Jobs.Select(j => j.WorkItemId));
        Assert.Equal([ofVision], (await _host.Query(new FindNextJobQuery(Vision: true))).Jobs.Select(j => j.WorkItemId));
        await _host.RunPanel(_other, ofVision); // approved: an analysis waits, which a human may do too
        _host.ActAs(_owner);
        Assert.Equal(2, (await _host.Query(new FindNextJobQuery())).Jobs.Count);

        await Save(); // a draft again: the loop gets nothing
        _host.ActAs(_other);
        Assert.Empty((await _host.Query(new FindNextJobQuery(Vision: true))).Jobs);
    }

    [Fact]
    public async Task With_approvals_the_approved_vision_approves_its_features_only_when_agents_may_approve()
    {
        await _host.Send(new ChangeSettingCommand(SettingKeys.MinimumApprovals, "1"));
        await Approved();
        _host.ActAs(_agent);
        var id = (await _host.Send(new CreateFeatureCommand("Sell a product", "", null, 1))).Value;
        await _host.Send(new SaveDraftCommand(id, "# Sell"));
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SubmitFeatureCommand(id, []))).Error?.Kind);

        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsApproveFeature, "true"));
        _host.ActAs(_agent);
        Assert.True((await _host.Send(new SubmitFeatureCommand(id, []))).IsSuccess);
        Assert.Equal(WorkItemStatus.WaitingForApproval, Assert.Single((await View()).Features).Status); // a panel of agents decides
        Assert.Equal(PanelStep.Passed, (await _host.RunPanel(_agent, id)).Step);
        Assert.Equal(WorkItemStatus.Accepted, Assert.Single((await View()).Features).Status);
    }

    [Fact]
    public async Task What_agents_do_for_the_vision_passes_every_gate_in_solo_and_an_expert_sees_what_was_decided()
    {
        await Approved();
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsApproveFeature, "true"));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsConfirmAnalysis, "true"));
        var order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
        _host.ActAs(_agent);
        var id = await Submitted("Sell a product", 1);

        Assert.Equal(["Feature Waiting ", "Analysis NoDecisionRecorded ", "Design NoDecisionRecorded ", "Code NoDecisionRecorded "], await Gates(id));
        Assert.Equal((ReviewGate.Feature, PanelStep.Passed), Of(await _host.RunPanel(_agent, id)));

        Assert.Equal("analyze", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        await _host.Handoff(id, "analyze");
        Assert.True((await _host.Send(Analysis(id, order))).Value.AwaitingConfirmation);
        Assert.Equal((ReviewGate.Analysis, PanelStep.Passed), Of(await _host.RunPanel(_agent, id)));

        Assert.Equal("design", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        await _host.Handoff(id, "design");
        Assert.True((await _host.Send(new SaveDesignCommand(id, "Approach.", ["Write it"], null))).Value.ReviewRequired);
        Assert.Equal(["Feature Passed panel", "Analysis Passed panel", "Design Waiting ", "Code NoDecisionRecorded "], await Gates(id));
        Assert.Equal((ReviewGate.Design, PanelStep.Passed), Of(await _host.RunPanel(_agent, id)));
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);

        static (ReviewGate, PanelStep) Of(PanelResult result) => (result.Gate, result.Step);
    }

    [Fact]
    public async Task Without_the_agents_settings_a_human_decides_the_gates_of_the_vision_and_the_work_of_a_human_keeps_the_rules_of_solo()
    {
        await Approved();
        var order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
        var pauses = (await View()).Pauses;
        Assert.Contains(pauses, p => p.Contains(SettingKeys.AgentsApproveFeature));
        Assert.Contains(pauses, p => p.Contains(SettingKeys.AgentsConfirmAnalysis));
        _host.ActAs(_agent);
        var ofAgent = await Submitted("Sell a product", 1);
        Assert.Empty((await _host.Query(new FindNextJobQuery(Vision: true))).Jobs);

        _host.ActAs(_owner);
        Assert.True((await _host.Send(new RecordDecisionCommand(ofAgent, ApprovalDecision.Approved, null))).IsSuccess);
        var ofHuman = await Submitted("Print a receipt", 2);
        Assert.Equal(2, (await View()).Features.Count(f => f.Status == WorkItemStatus.Accepted));
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).AnalyzeNow!); // the loop analyzes them on its own branch
        await _host.Send(new ClaimJobCommand(ofHuman));
        Assert.False((await _host.Send(Analysis(ofHuman, order))).Value.AwaitingConfirmation);
        Assert.False((await _host.Send(new SaveDesignCommand(ofHuman, "Approach.", ["Write it"], null))).Value.ReviewRequired);
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(ofHuman))).Value.Job);
    }

    [Fact]
    public async Task The_vision_is_achieved_when_every_criterion_is_met_with_evidence_and_nothing_is_open()
    {
        await Approved();
        _host.ActAs(_agent);
        Assert.True((await _host.Send(new StartVisionRoundCommand())).IsSuccess);
        _host.ActAs(_other);
        Assert.Contains("Another agent", (await _host.Send(new StartVisionRoundCommand())).Error!.Message);

        _host.ActAs(_agent);
        var open = await Submitted("Sell a product", 1);
        Assert.Contains("one result for each", (await Check((1, true, "Ran it."))).Error!.Message);
        Assert.Contains("no evidence", (await Check((1, true, "Ran it."), (2, true, " "))).Error!.Message);
        Assert.Contains("still open", (await Check((1, true, "Ran it."), (2, true, "Ran it."))).Error!.Message);

        Assert.True((await Check((1, true, "Ran it."), (2, false, "No receipt."))).IsSuccess);
        var view = await View();
        Assert.Equal((VisionStatus.Approved, 1), (view.Status, view.Criteria.Count(c => c.IsMet)));

        _host.ActAs(_owner);
        Assert.True((await _host.Send(new CancelWorkItemCommand(open, "Not needed."))).IsSuccess);
        _host.ActAs(_other); // the check ended the round, so another agent may go on
        Assert.True((await _host.Send(new StartVisionRoundCommand())).IsSuccess);
        Assert.True((await Check((1, true, "Ran it."), (2, true, "Printed."))).IsSuccess);
        Assert.Equal(VisionStatus.Achieved, (await View()).Status);

        _host.Clock.Now = _host.Clock.Now.AddMinutes(1); // the newest vision counts
        await Save(); // the next vision is a new one
        Assert.Empty((await View()).Features);
    }

    [Fact]
    public async Task The_vision_names_the_settings_that_stop_a_loop()
    {
        await Approved();
        Assert.Contains((await View()).Blockers, b => b.StartsWith(SettingKeys.AgentsCompleteFeature, StringComparison.Ordinal));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "true"));
        Assert.Empty((await View()).Blockers);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam));
        Assert.Contains((await View()).Pauses, p => p.Contains("agent panel sends a feature to a human"));
        Assert.DoesNotContain((await View()).Pauses, p => p.Contains("reviews each design")); // a panel of agents does
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsDesignReview, "false"));
        Assert.Contains((await View()).Pauses, p => p.Contains("reviews each design"));
    }

    [Fact]
    public async Task The_interview_saves_drafts_and_the_vision_is_approved_only_with_criteria_and_no_open_questions()
    {
        _host.ActAs(_owner);
        var early = "## Purpose\nSell products.\n\n## Open questions\n- Is the receipt printed or sent by email?\n- <!-- add more -->\n";
        Assert.True((await _host.Send(new SaveVisionCommand("A shop", early, []))).IsSuccess);
        Assert.Contains("no criteria", (await _host.Send(new ApproveVisionCommand())).Error?.Message);

        Assert.True((await _host.Send(new SaveVisionCommand("A shop", early, ["A sale has a total."]))).IsSuccess);
        var refused = await _host.Send(new ApproveVisionCommand());
        Assert.Equal(ErrorKind.Conflict, refused.Error?.Kind);
        Assert.Contains("1 open question(s)", refused.Error?.Message);
        Assert.Contains("printed or sent by email", refused.Error?.Message);

        var answered = "## Purpose\nSell products.\n\n## Business rules\n- The receipt is sent by email.\n\n## Open questions\nNone.\n";
        Assert.True((await _host.Send(new SaveVisionCommand("A shop", answered, ["A sale has a total."]))).IsSuccess);
        Assert.True((await _host.Send(new ApproveVisionCommand())).IsSuccess);
    }

    // ---- Helpers ----

    private async Task Save(int maxFeatures = 5)
    {
        _host.ActAs(_owner);
        var saved = await _host.Send(new SaveVisionCommand("A shop that sells", "Sell products.", ["A sale has a total.", "A sale has a receipt."], maxFeatures));
        Assert.True(saved.IsSuccess, saved.ToString());
    }

    private async Task Approved(int maxFeatures = 5)
    {
        await Save(maxFeatures);
        Assert.True((await _host.Send(new ApproveVisionCommand())).IsSuccess);
    }

    private async Task<Guid> Submitted(string title, int? criterion)
    {
        var id = (await _host.Send(new CreateFeatureCommand(title, "", null, criterion))).Value;
        await _host.Send(new SaveDraftCommand(id, $"# {title}"));
        Assert.True((await _host.Send(new SubmitFeatureCommand(id, []))).IsSuccess);
        return id;
    }

    /// <summary>What a panel expert sees of the gates, from its claim.</summary>
    private async Task<List<string>> Gates(Guid id)
    {
        _host.ActAs(_agent);
        var claimed = await _host.Send(new ClaimJobCommand(id));
        Assert.True(claimed.IsSuccess, claimed.ToString());
        return claimed.Value.Gates!.Select(g => $"{g.Gate} {g.State} {g.DecidedBy}").ToList();
    }

    private static SaveAnalysisCommand Analysis(Guid id, Guid owner) =>
        new(id, [new RequirementInput(RequirementKind.Functional, "X.")], owner, [owner], [], [], Difficulty.Low, 0.1, "Reasons.");

    private async Task<VisionView> View() => (await _host.Query(new GetVisionQuery())).Value;

    private Task<Result> Check(params (int Number, bool Met, string Evidence)[] results) =>
        _host.Send(new RecordVisionCheckCommand(results.Select(r => new CriterionResult(r.Number, r.Met, r.Evidence)).ToList()));
}
