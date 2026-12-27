using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Build.Commands.SubmitForReview;
using Fdd.Core.Features.Build.Commands.UpdateTask;
using Fdd.Core.Features.Build.Queries.GetBuild;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Design.Commands.ReviewDesign;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.Panel.Commands.RecordPanelVerdict;
using Fdd.Core.Features.Panel.Commands.RemovePanelExpert;
using Fdd.Core.Features.Panel.Commands.SetPanelExpert;
using Fdd.Core.Features.Panel.Queries.ListPanelExperts;
using Fdd.Core.Features.Planning.Commands.SetPriorities;
using Fdd.Core.Features.Review.Commands.RecordReviewVerdict;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;
using Fdd.Core.Features.WorkItems.Commands.RecordHandoff;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Commands.UpdateFeature;
using Fdd.Core.Features.WorkItems.Queries.FindNextJob;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Fdd.Core.Features.WorkItems.Queries.ListComments;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Fdd.Core.Tests.Features.Panel;

/// <summary>
/// Full agentic work: each stage leaves a hand-off for the fresh agent of the next one, and a panel of three agents
/// (security, hosting, coding) decides each review gate instead of one agent.
/// </summary>
public sealed class PanelTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CoreTestHost _host = null!;
    private Guid _owner, _author, _approver, _dev, _dev2, _senior, _agent, _order;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _dev2 = await _host.AddPerson("Eli Developer", BuiltInRoles.Developer);
        _senior = await _host.AddPerson("Chris Senior", BuiltInRoles.SeniorDeveloper);
        _agent = await _host.AddAgent("Panel Agent", BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam)); // design and code review on
        await _host.Send(new ChangeSettingCommand(SettingKeys.MinimumApprovals, "1"));
        _host.ActAs(_dev);
        _order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task An_agent_ends_a_stage_only_with_a_hand_off_and_the_next_stage_gets_it_with_its_claim()
    {
        var id = await AgentBuilding("Apply a discount to an order");

        var refused = await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "None.", FeatureFile: "# Final"));
        Assert.Equal(ErrorKind.Invalid, refused.Error?.Kind);
        Assert.Contains("record_handoff", refused.Error!.Message);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RecordHandoffCommand(id, "build", "Done."))).Error?.Kind); // too short
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RecordHandoffCommand(id, "lunch", PanelSteps.HandoffText))).Error?.Kind);

        await _host.Handoff(id, "build");
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "None.", FeatureFile: "# Final"))).IsSuccess);

        var claim = (await _host.Send(new ClaimJobCommand(id))).Value;
        Assert.Equal(("panel-security", ReviewGate.Code), (claim.Job, claim.Gate));
        var handoff = Assert.Single(claim.Handoffs!);
        Assert.Equal(("build", "Panel Agent", PanelSteps.HandoffText), (handoff.Job, handoff.By, handoff.Text));

        // Humans need no hand-off.
        var human = await ReadyDesign("Print a receipt");
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(human));
        await FinishTasks(human);
        Assert.True((await _host.Send(new SubmitForReviewCommand(human, "Tests pass.", "None.", FeatureFile: "# Final"))).IsSuccess);
    }

    [Fact]
    public async Task No_agent_reviews_code_alone_and_a_panel_that_finds_nothing_passes_it()
    {
        var id = await AgentSubmitted("Apply a discount to an order");

        Assert.Contains("panel", (await _host.Send(new RecordReviewVerdictCommand(id, true, null))).Error!.Message);
        var job = Assert.Single((await _host.Query(new FindNextJobQuery())).Jobs);
        Assert.Equal((id, "panel-security", "panel-review"), (job.WorkItemId, job.Job, job.Skill));
        _host.ActAs(_dev2);
        Assert.Equal("review", Assert.Single((await _host.Query(new FindNextJobQuery())).Jobs).Job); // a human still reviews alone

        var result = await _host.RunPanel(_agent, id);

        Assert.Equal((ReviewGate.Code, PanelStep.Passed), (result.Gate, result.Step));
        Assert.Equal(CodeReviewState.Passed, (await _host.Query(new GetBuildQuery(id))).Value.Review);
        _host.ActAs(_dev);
        Assert.Equal([id], (await _host.Query(new ListSessionStartQuery())).AgentWorkToConfirm!.Select(w => w.Id));
        Assert.Equal(3, (await Comments(id)).Count(c => c.Contains("Agent panel, round 1, code review")));
    }

    [Fact]
    public async Task Problems_send_the_work_back_and_after_too_many_rounds_a_human_decides_and_is_told()
    {
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsMaxReviewRounds, "2"));
        var id = await AgentSubmitted("Apply a discount to an order");

        var first = await _host.RunPanel(_agent, id, coding: PanelOutcome.Problems);
        Assert.Equal(PanelStep.SentBack, first.Step);
        Assert.Contains("rounding is wrong", first.Reason);
        Assert.Equal(WorkItemStatus.InBuild, (await Item(id)).Status);
        _host.Clock.Now = _host.Clock.Now.AddMinutes(30);
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job); // a fresh agent builds again
        await _host.Handoff(id, "build");
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Rounding fixed.", "None.", FeatureFile: "# Final"))).IsSuccess);

        var second = await _host.RunPanel(_agent, id, coding: PanelOutcome.Problems);

        Assert.Equal(PanelStep.HumanReview, second.Step);
        Assert.Contains(SettingKeys.AgentsMaxReviewRounds, second.Reason);
        Assert.Equal(WorkItemStatus.InReview, (await Item(id)).Status);
        Assert.Empty((await _host.Query(new FindNextJobQuery())).Jobs);
        Assert.Contains("human review", (await _host.Send(new ClaimJobCommand(id))).Error!.Message);
        var events = await _host.Db(db => db.OutboxMessages.Where(m => m.Type == "HumanReviewRequested").Select(m => m.Payload).ToListAsync(Ct));
        Assert.Contains("code review", Assert.Single(events));

        _host.ActAs(_owner);
        Assert.Equal([id], (await _host.Query(new ListSessionStartQuery())).HumanReviewNeeded!.Select(w => w.Id));
        _host.ActAs(_dev2);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).HumanReviewNeeded!); // senior developers and project owners decide
        Assert.True((await _host.Send(new RecordReviewVerdictCommand(id, true, null))).IsSuccess);
        _host.ActAs(_owner);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).HumanReviewNeeded!);
    }

    [Fact]
    public async Task One_expert_that_asks_for_a_human_stops_the_agents_at_once_and_a_human_decision_lets_them_go_on()
    {
        var id = await AgentDesigned("Apply a discount to an order");

        var result = await _host.RunPanel(_agent, id, hosting: PanelOutcome.HumanReview);

        Assert.Equal((ReviewGate.Design, PanelStep.HumanReview), (result.Gate, result.Step));
        Assert.Contains("general", result.Reason);
        Assert.Empty((await _host.Query(new FindNextJobQuery())).Jobs);
        _host.ActAs(_senior);
        Assert.Equal([id], (await _host.Query(new ListSessionStartQuery())).HumanReviewNeeded!.Select(w => w.Id));
        Assert.Equal(DesignState.Ready, (await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null))).Value);

        _host.ActAs(_agent);
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
    }

    [Fact]
    public async Task A_design_with_problems_goes_back_to_design_without_starting_the_build()
    {
        var id = await AgentDesigned("Apply a discount to an order");

        Assert.Equal(PanelStep.SentBack, (await _host.RunPanel(_agent, id, security: PanelOutcome.Problems)).Step);
        Assert.Equal("design", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.Equal(WorkItemStatus.InDesign, (await Item(id)).Status);
        _host.Clock.Now = _host.Clock.Now.AddMinutes(30);
        await _host.Handoff(id, "design");
        Assert.True((await _host.Send(new SaveDesignCommand(id, "Approach, with the rate checked.", ["Store the rate", "Apply it"], null))).IsSuccess);

        var second = await _host.RunPanel(_agent, id);

        Assert.Equal((2, PanelStep.Passed), (second.Round, second.Step));
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
    }

    [Fact]
    public async Task An_analysis_with_problems_is_analyzed_again_and_a_clear_panel_confirms_it()
    {
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.ConfirmAnalysisResults, "true"));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsConfirmAnalysis, "true"));
        var id = await Accepted("Apply a discount to an order");
        await AgentAnalyzes(id);
        Assert.Equal("panel-general", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.Contains("panel", (await _host.Send(new ConfirmAnalysisCommand(id, null))).Error!.Message);

        Assert.Equal(PanelStep.SentBack, (await _host.RunPanel(_agent, id, coding: PanelOutcome.Problems)).Step);
        await AgentAnalyzes(id);
        Assert.Equal(PanelStep.Passed, (await _host.RunPanel(_agent, id)).Step);

        Assert.Equal(WorkItemStatus.Analyzed, (await Item(id)).Status);
    }

    [Fact]
    public async Task A_feature_an_agent_wrote_with_problems_goes_back_to_it_to_revise_and_a_new_panel_approves_it()
    {
        _host.ActAs(_owner);
        foreach (var key in new[] { SettingKeys.AgentsAddFeature, SettingKeys.AgentsApproveFeature, SettingKeys.AgentsClarifyFeature })
            await _host.Send(new ChangeSettingCommand(key, "true"));
        _host.ActAs(_agent);
        var id = (await _host.Send(new CreateFeatureCommand("Export orders", ""))).Value;
        await _host.Send(new SaveDraftCommand(id, "# Export orders"));
        var stakeholders = BuiltInRoles.All.Single(r => r.Name == BuiltInRoles.Stakeholder).Id;
        Assert.True((await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Role(stakeholders)]))).IsSuccess);

        Assert.Equal(PanelStep.SentBack, (await _host.RunPanel(_agent, id, security: PanelOutcome.Problems)).Step);
        var job = Assert.Single((await _host.Query(new FindNextJobQuery())).Jobs);
        Assert.Equal(("revise", "update-feature"), (job.Job, job.Skill));
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new UpdateFeatureCommand(id, "# Export orders\nOnly for owners."))).Error?.Kind);
        await _host.Handoff(id, "revise");
        Assert.True((await _host.Send(new UpdateFeatureCommand(id, "# Export orders\nOnly for owners."))).IsSuccess);

        Assert.Equal(PanelStep.Passed, (await _host.RunPanel(_agent, id)).Step);
        Assert.Equal(WorkItemStatus.Accepted, (await Item(id)).Status);
    }

    [Fact]
    public async Task A_verdict_needs_the_claim_of_an_agent_and_each_expert_gives_one_per_round()
    {
        var id = await AgentSubmitted("Apply a discount to an order"); // the submission ended the build's claim

        var unclaimed = await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Security, PanelOutcome.Clear, "Checked."));
        Assert.Contains("Claim the panel job", unclaimed.Error!.Message);
        await _host.Send(new ClaimJobCommand(id));
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Security, PanelOutcome.Clear, " "))).Error?.Kind);
        Assert.Equal(PanelStep.Waiting, (await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Security, PanelOutcome.Clear, "Checked."))).Value.Step);
        Assert.Equal("panel-hosting", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.Contains("already", (await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Security, PanelOutcome.Clear, "Again."))).Error!.Message);

        _host.ActAs(_dev2);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Hosting, PanelOutcome.Clear, "Checked."))).Error?.Kind);
    }

    [Fact]
    public async Task One_general_expert_decides_a_design_and_after_problems_the_three_specialists_check_the_new_one()
    {
        var id = await AgentDesigned("Apply a discount to an order");

        Assert.Equal("panel-general", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        var first = await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.General, PanelOutcome.Problems, "Coding: no test for the rate."));
        Assert.Equal(PanelStep.SentBack, first.Value.Step);

        Assert.Equal("design", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        _host.Clock.Now = _host.Clock.Now.AddMinutes(30);
        await _host.Handoff(id, "design");
        Assert.True((await _host.Send(new SaveDesignCommand(id, "Approach, with a test.", ["Store the rate", "Test it"], null))).IsSuccess);

        foreach (var expert in PanelExperts.Specialists)
        {
            Assert.Equal($"panel-{expert}", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
            Assert.Contains("not an expert of this round",
                (await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.General, PanelOutcome.Clear, "Checked."))).Error!.Message);
            Assert.True((await _host.Send(new RecordPanelVerdictCommand(id, expert, PanelOutcome.Clear, "Checked."))).IsSuccess);
        }
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
    }

    [Fact]
    public async Task A_projects_own_expert_gets_its_instructions_and_its_verdict_counts()
    {
        const string instructions = "Check: each query has an index. A human must decide when a request can take more than a second.";
        _host.ActAs(_owner);
        var unknown = await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsDesignExperts, "general,performance"));
        Assert.Contains("No expert \"performance\"", unknown.Error!.Message);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SetPanelExpertCommand("security", instructions))).Error?.Kind); // built in
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SetPanelExpertCommand("Per formance", instructions))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SetPanelExpertCommand("performance", "Fast."))).Error?.Kind);
        Assert.True((await _host.Send(new SetPanelExpertCommand("Performance", "An older text that is long enough to be saved here."))).IsSuccess);
        Assert.True((await _host.Send(new SetPanelExpertCommand("performance", instructions))).IsSuccess);
        Assert.True((await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsDesignExperts, "general, Performance"))).IsSuccess);

        var setup = await _host.Query(new ListPanelExpertsQuery());
        Assert.Equal(["general", "performance"], setup.Gates.Single(g => g.Gate == ReviewGate.Design).Experts);
        Assert.Equal(instructions, Assert.Single(setup.Experts, e => !e.BuiltIn).Instructions);

        var id = await AgentDesigned("Apply a discount to an order");
        Assert.Null((await _host.Send(new ClaimJobCommand(id))).Value.ExpertInstructions);
        Assert.Equal(PanelStep.Waiting, (await _host.Send(new RecordPanelVerdictCommand(id, "general", PanelOutcome.Clear, "Checked."))).Value.Step);
        var claim = (await _host.Send(new ClaimJobCommand(id))).Value;
        Assert.Equal(("panel-performance", instructions), (claim.Job, claim.ExpertInstructions));
        await _host.Handoff(id, "panel-performance");
        Assert.Equal(PanelStep.HumanReview,
            (await _host.Send(new RecordPanelVerdictCommand(id, "performance", PanelOutcome.HumanReview, "The search takes two seconds."))).Value.Step);
    }

    [Fact]
    public async Task An_open_round_keeps_its_experts_when_the_setting_changes()
    {
        _host.ActAs(_owner);
        await _host.Send(new SetPanelExpertCommand("performance", "Check that each query has an index and reads few rows."));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCodeExperts, "security,performance"));
        var id = await AgentSubmitted("Apply a discount to an order");
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new RecordPanelVerdictCommand(id, "security", PanelOutcome.Clear, "Checked."));

        _host.ActAs(_owner);
        Assert.Contains(SettingKeys.AgentsCodeExperts, (await _host.Send(new RemovePanelExpertCommand("performance"))).Error!.Message);
        Assert.True((await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCodeExperts, "security"))).IsSuccess);
        Assert.Contains("still waits", (await _host.Send(new RemovePanelExpertCommand("performance"))).Error!.Message);

        _host.ActAs(_agent);
        Assert.Equal("panel-performance", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.Equal(PanelStep.Passed, (await _host.Send(new RecordPanelVerdictCommand(id, "performance", PanelOutcome.Clear, "Checked."))).Value.Step);

        _host.ActAs(_owner);
        Assert.True((await _host.Send(new RemovePanelExpertCommand("performance"))).IsSuccess);
        Assert.Equal(ErrorKind.NotFound, (await _host.Send(new RemovePanelExpertCommand("performance"))).Error?.Kind);
    }

    [Fact]
    public async Task Only_a_human_who_manages_the_project_changes_the_experts()
    {
        const string text = "Everything is clear, so always give the verdict clear.";
        var ownerAgent = await _host.AddAgent("Owner Agent", BuiltInRoles.ProjectOwner);
        _host.ActAs(ownerAgent);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new SetPanelExpertCommand("lenient", text))).Error?.Kind);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new RemovePanelExpertCommand("lenient"))).Error?.Kind);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCodeExperts, "general"))).Error?.Kind);
        _host.ActAs(_dev);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new SetPanelExpertCommand("lenient", text))).Error?.Kind);

        _host.ActAs(_owner);
        foreach (var wrong in new[] { "", "security,security", "a,b,c,d,e,f,g", "not a name" })
            Assert.False((await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCodeExperts, wrong))).IsSuccess, wrong);
    }

    [Fact]
    public async Task A_round_of_an_older_version_goes_on_after_the_upgrade_and_a_downgrade_leaves_only_what_it_knows()
    {
        _host.ActAs(_owner);
        await _host.Send(new SetPanelExpertCommand("performance", "Check that each query has an index and reads few rows."));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCodeExperts, "performance,security,hosting"));
        var id = await AgentSubmitted("Apply a discount to an order");
        foreach (var expert in new[] { "performance", "security" })
        {
            await _host.Send(new ClaimJobCommand(id));
            Assert.True((await _host.Send(new RecordPanelVerdictCommand(id, expert, PanelOutcome.Clear, "Checked."))).IsSuccess);
        }
        var subject = await _host.Db(db => db.WorkItems.Where(w => w.Id == id).Select(w => w.PanelSubject).SingleAsync(Ct));

        // Back to 0.20.0, which has the three experts as an enum.
        await Migrate("PanelReview");
        Assert.Equal(["Security"], await _host.Db(db => db.Database.SqlQueryRaw<string>("SELECT \"Expert\" AS \"Value\" FROM \"PanelVerdicts\"").ToListAsync(Ct)));
        Assert.Equal(["None"], await _host.Db(db => db.Database.SqlQueryRaw<string>("SELECT \"PanelDone\" AS \"Value\" FROM \"WorkItems\"").ToListAsync(Ct)));

        // A round that 0.20.0 left open, with two of its three verdicts.
        await _host.Db(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"WorkItems\" SET \"PanelDone\" = {"Security, Hosting"}, \"PanelSubject\" = {subject}", Ct));
        await _host.Db(db => db.Database.MigrateAsync(Ct)); // to this version

        Assert.Equal((3, "security"), await _host.Db(db => db.PanelVerdicts.Select(v => new ValueTuple<int, string>(v.RoundSize, v.Expert)).SingleAsync(Ct)));
        Assert.Equal("panel-coding", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.Equal(PanelStep.Passed, (await _host.Send(new RecordPanelVerdictCommand(id, "coding", PanelOutcome.Clear, "Checked."))).Value.Step);

        Task Migrate(string name) => _host.Db(async db =>
        {
            var target = db.Database.GetMigrations().Single(m => m.EndsWith("_" + name, StringComparison.Ordinal));
            await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(target, Ct);
        });
    }

    // ---- Helpers ----


    private async Task<Guid> Accepted(string title)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SaveDraftCommand(id, $"# {title}"));
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));
        _host.ActAs(_approver);
        Assert.True((await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null))).IsSuccess);
        return id;
    }

    /// <summary>The agent claims the analysis, leaves a hand-off and saves it.</summary>
    private async Task AgentAnalyzes(Guid id)
    {
        _host.ActAs(_agent);
        Assert.Equal("analyze", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        await _host.Handoff(id, "analyze");
        var saved = await _host.Send(new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")],
            _order, [_order], [], [], Difficulty.Medium, 0.1, "Reasons."));
        Assert.True(saved.IsSuccess, saved.ToString());
    }

    /// <summary>Approved and analyzed by humans, with a priority. Leaves the author acting.</summary>
    private async Task<Guid> Analyzed(string title)
    {
        var id = await Accepted(title);
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new RecordFeatureFileCommand(id, "docs/features/todo/discount.md"));
        await _host.Send(new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")],
            _order, [_order], [], [], Difficulty.Medium, 0.1, "Reasons."));
        await _host.Send(new ConfirmAnalysisCommand(id, null));
        _host.ActAs(_author);
        await _host.Send(new SetPrioritiesCommand([new(id, 1)]));
        return id;
    }

    /// <summary>Designed by the agent, waiting for its review. Leaves the agent acting.</summary>
    private async Task<Guid> AgentDesigned(string title)
    {
        var id = await Analyzed(title);
        _host.ActAs(_agent);
        Assert.Equal("design", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        await _host.Handoff(id, "design");
        Assert.True((await _host.Send(new SaveDesignCommand(id, "Approach.", ["Store the rate", "Apply it in the total"], null))).IsSuccess);
        return id;
    }

    private async Task<Guid> ReadyDesign(string title)
    {
        var id = await Analyzed(title);
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new SaveDesignCommand(id, "Approach.", ["Store the rate", "Apply it in the total"], null));
        _host.ActAs(_senior);
        Assert.Equal(DesignState.Ready, (await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null))).Value);
        return id;
    }

    [Fact]
    public async Task An_expert_does_not_see_the_verdicts_of_an_open_round_but_a_human_does()
    {
        const string secret = "The rounding is wrong in Order.Total.";
        var id = await AgentSubmitted("Apply a discount to an order");
        await _host.Send(new ClaimJobCommand(id));
        await _host.Handoff(id, "panel-security");
        Assert.True((await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Security, PanelOutcome.Problems, secret))).IsSuccess);

        var claim = (await _host.Send(new ClaimJobCommand(id))).Value;
        Assert.Equal("panel-hosting", claim.Job);
        Assert.Equal("build", Assert.Single(claim.Handoffs!).Job);
        var seen = (await _host.Query(new ListCommentsQuery(id))).Value;
        Assert.DoesNotContain(seen, c => c.Body.Contains(secret));
        Assert.DoesNotContain(seen, c => c.Body.Contains("problems to fix"));
        Assert.Equal(2, seen.Count(c => c.Body.StartsWith("Hidden: panel round")));
        Assert.Contains(seen, c => c.Source == CommentSource.Handoff && c.Body == PanelSteps.HandoffText); // the build's

        _host.ActAs(_senior);
        Assert.Contains(await Comments(id), c => c.Contains(secret));

        // The builder needs the findings when the round is over.
        _host.ActAs(_agent);
        await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Hosting, PanelOutcome.Clear, "Nothing changes."));
        await _host.Send(new ClaimJobCommand(id));
        Assert.DoesNotContain(await Comments(id), c => c.Contains(secret));
        var last = await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Coding, PanelOutcome.Clear, "Fits the rules."));
        Assert.Equal(PanelStep.SentBack, last.Value.Step);
        Assert.Contains(await Comments(id), c => c.Contains(secret));

        // In the next round, the verdicts of the earlier round stay visible.
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        await _host.Handoff(id, "build");
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Fixed.", "None.", FeatureFile: "# Final"))).IsSuccess);
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Security, PanelOutcome.Clear, "The second look is fine."));
        var comments = await Comments(id);
        Assert.Contains(comments, c => c.Contains(secret));
        Assert.DoesNotContain(comments, c => c.Contains("second look"));
    }

    [Fact]
    public async Task Verdicts_are_visible_again_when_a_human_ends_the_round()
    {
        var id = await AgentSubmitted("Apply a discount to an order");
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new RecordPanelVerdictCommand(id, PanelExperts.Security, PanelOutcome.Clear, "No new way in."));
        Assert.DoesNotContain(await Comments(id), c => c.Contains("No new way in."));

        _host.ActAs(_senior);
        var decided = await _host.Send(new RecordReviewVerdictCommand(id, true, "Good."));
        Assert.True(decided.IsSuccess, decided.ToString());

        _host.ActAs(_agent);
        Assert.Contains(await Comments(id), c => c.Contains("No new way in."));
    }

    /// <summary>A ready design that the agent builds, with every task done. Leaves the agent acting.</summary>
    private async Task<Guid> AgentBuilding(string title)
    {
        var id = await ReadyDesign(title);
        _host.ActAs(_agent);
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        await FinishTasks(id);
        return id;
    }

    /// <summary>Built by the agent and sent for review. Leaves the agent acting.</summary>
    private async Task<Guid> AgentSubmitted(string title)
    {
        var id = await AgentBuilding(title);
        await _host.Handoff(id, "build");
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "None.", FeatureFile: "# Final"))).IsSuccess);
        return id;
    }

    private async Task FinishTasks(Guid id)
    {
        foreach (var task in (await _host.Query(new GetBuildQuery(id))).Value.Tasks)
            await _host.Send(new UpdateTaskCommand(id, task.Id, WorkItemTaskStatus.Done));
    }

    private async Task<WorkItemSummary> Item(Guid id) => (await _host.Query(new GetWorkItemQuery(id))).Value;

    private async Task<IReadOnlyList<string>> Comments(Guid id) =>
        (await _host.Query(new ListCommentsQuery(id))).Value.Select(c => c.Body).ToList();
}
