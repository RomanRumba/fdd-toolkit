using Fdd.Core.Tests.Features.Panel;
using Fdd.Core.Features.Analysis.Commands.DismissFinding;
using Fdd.Core.Features.Analysis.Commands.RecordFindings;
using Fdd.Core.Persistence;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Build.Commands.AddTask;
using Fdd.Core.Features.Build.Commands.SubmitForReview;
using Fdd.Core.Features.Build.Commands.UpdateTask;
using Fdd.Core.Features.Build.Queries.GetBuild;
using Fdd.Core.Features.Classes.Commands.AddEntry;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Design.Commands.ReviewDesign;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.Design.Queries.GetDesign;
using Fdd.Core.Features.Documents.Queries.GetDocumentVersion;
using Fdd.Core.Features.People.Commands.AssignRole;
using Fdd.Core.Features.People.Commands.RemoveRole;
using Fdd.Core.Features.People.Queries.GetAgentActivity;
using Fdd.Core.Features.Planning.Commands.SetPriorities;
using Fdd.Core.Features.Review.Commands.ConfirmCompletion;
using Fdd.Core.Features.Review.Commands.RecordReviewVerdict;
using Fdd.Core.Features.Review.Commands.ReturnToBuild;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Commands.UpdateFeature;
using Fdd.Core.Features.WorkItems.Queries.FindNextJob;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Features.Build;

public sealed class BuildTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CoreTestHost _host = null!;
    private Guid _owner, _author, _approver, _dev, _dev2, _senior, _order;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _dev2 = await _host.AddPerson("Eli Developer", BuiltInRoles.Developer);
        _senior = await _host.AddPerson("Chris Senior", BuiltInRoles.SeniorDeveloper);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam)); // design and code review on, self-approval blocked
        _host.ActAs(_dev);
        _order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Claiming_a_ready_design_starts_the_build_and_after_that_a_change_is_a_new_feature()
    {
        var id = await ReadyDesign("Apply a discount to an order");
        _host.ActAs(_dev);

        var claim = await _host.Send(new ClaimJobCommand(id));

        Assert.Equal("build", claim.Value.Job);
        var build = await Build(id);
        Assert.Equal(WorkItemStatus.InBuild, build.Status);
        Assert.Matches("^FDD-[0-9a-f]{8}$", build.Ref);
        Assert.Equal(build.Ref, (await _host.Query(new GetWorkItemQuery(id))).Value.Ref);

        _host.ActAs(_author);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new UpdateFeatureCommand(id, "Changed."))).Error?.Kind);
    }

    [Fact]
    public async Task Tasks_record_progress_and_new_ones_are_added_at_the_end()
    {
        var id = await Building("Apply a discount to an order");
        var tasks = (await Build(id)).Tasks;

        Assert.True((await _host.Send(new UpdateTaskCommand(id, tasks[0].Id, WorkItemTaskStatus.Done))).IsSuccess);
        Assert.True((await _host.Send(new AddTaskCommand(id, "Handle refunds"))).IsSuccess);

        var build = await Build(id);
        Assert.Equal((1, 3), (build.TasksDone, build.TasksTotal));
        Assert.Equal(("Handle refunds", 3), (build.Tasks[^1].Title, build.Tasks[^1].Order));
        Assert.NotNull(build.Tasks[0].CompletedAt);

        _host.ActAs(_dev2);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new UpdateTaskCommand(id, tasks[1].Id, WorkItemTaskStatus.Done))).Error?.Kind);
    }

    [Fact]
    public async Task Code_goes_to_review_only_when_every_task_is_done_and_not_to_its_builder()
    {
        var id = await Building("Apply a discount to an order");

        var early = await _host.Send(new SubmitForReviewCommand(id, "Discounts.", "None.", FeatureFile: "# Final"));
        Assert.Contains("Open:", early.Error!.Message);

        await FinishTasks(id);
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "OrderTotals applies the rate.", "None.", FeatureFile: "# Final"))).IsSuccess);
        var build = await Build(id);
        Assert.Equal((WorkItemStatus.InReview, CodeReviewState.Pending, "OrderTotals applies the rate."), (build.Status, build.Review, build.ReviewSummary));

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ClaimJobCommand(id))).Error?.Kind);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new RecordReviewVerdictCommand(id, true, null))).Error?.Kind);

        _host.ActAs(_dev2);
        Assert.Equal([id], (await _host.Query(new ListSessionStartQuery())).CodeReviewsWaiting.Select(w => w.Id));
        Assert.Equal("review", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
    }

    [Fact]
    public async Task Changes_requested_send_the_feature_back_to_build_until_a_new_review_passes()
    {
        var id = await Submitted("Apply a discount to an order");
        _host.ActAs(_dev2);

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RecordReviewVerdictCommand(id, false, " "))).Error?.Kind);
        Assert.True((await _host.Send(new RecordReviewVerdictCommand(id, false, "Rounding is untested."))).IsSuccess);
        Assert.Equal((WorkItemStatus.InBuild, CodeReviewState.ChangesRequested), ((await Build(id)).Status, (await Build(id)).Review));

        _host.ActAs(_dev);
        var work = Assert.Single((await _host.Query(new ListSessionStartQuery())).BuildWork);
        Assert.Contains("asked for changes", work.Note);

        _host.Clock.Now = _host.Clock.Now.AddHours(1);
        await _host.Send(new SubmitForReviewCommand(id, "Rounding tests added.", "None.", FeatureFile: "# Final"));
        _host.ActAs(_dev2);
        await _host.Send(new RecordReviewVerdictCommand(id, true, null));
        Assert.Equal(CodeReviewState.Passed, (await Build(id)).Review);
    }

    [Fact]
    public async Task Open_review_findings_that_matter_must_be_closed_before_completion()
    {
        var id = await Submitted("Apply a discount to an order");
        _host.ActAs(_dev2);
        var findings = (await _host.Send(new RecordFindingsCommand(id, CommentSource.Review,
        [
            new FindingInput(FindingSeverity.Minor, "\"1,5\" is read as 15.", "src/Order.cs:12"),
            new FindingInput(FindingSeverity.Info, "A clearer name would help.", "src/Order.cs:3"),
        ]))).Value;
        await _host.Send(new RecordReviewVerdictCommand(id, true, null));

        _host.ActAs(_dev);
        var refused = await _host.Send(new ConfirmCompletionCommand(id, "# Final"));
        Assert.Equal(ErrorKind.Conflict, refused.Error?.Kind);
        Assert.Contains("is read as 15", refused.Error!.Message);
        Assert.DoesNotContain("clearer name", refused.Error.Message); // info findings do not block

        Assert.True((await _host.Send(new DismissFindingCommand(id, findings[0], "Parsed with the invariant culture.", Fixed: true))).IsSuccess);
        Assert.True((await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).IsSuccess);
    }

    [Fact]
    public async Task Completing_archives_the_file_activates_proposed_entries_and_lists_unapplied_changes()
    {
        var id = await Submitted("Apply a discount to an order", new ProposedSchemaChange(_order, "Add Order.DiscountRate", SchemaImpact.Small));
        _host.ActAs(_dev);
        await _host.Send(new AddEntryCommand(_order, EntryKind.Decision, "Discounts apply before tax.", "Legal.", id, EntryAuthor.OwnerAgent));

        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).Error?.Kind); // review pending
        _host.ActAs(_dev2);
        await _host.Send(new RecordReviewVerdictCommand(id, true, null));

        _host.ActAs(_dev);
        var completed = await _host.Send(new ConfirmCompletionCommand(id, "# Apply a discount\n\nFinal content."));

        Assert.True(completed.IsSuccess, completed.ToString());
        Assert.Equal("docs/features/todo/discount.md", completed.Value.FileToRemove);
        Assert.Equal(1, completed.Value.EntriesActivated);
        Assert.Equal("Add Order.DiscountRate", Assert.Single(completed.Value.UnappliedSchemaChanges).Description);

        var summary = (await _host.Query(new GetWorkItemQuery(id))).Value;
        Assert.Equal((WorkItemStatus.Completed, (string?)null), (summary.Status, summary.FeatureFilePath));
        var document = (await _host.Query(new GetDocumentVersionQuery(id))).Value;
        Assert.True(document.IsFinal);
        Assert.Contains("Final content.", document.Content);
        Assert.Equal(EntryStatus.Active, await _host.Db(db => db.ClassDecisions.Select(d => d.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Without_code_review_a_finished_build_is_completed_directly()
    {
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.CodeReviewBeforeCompletion, "false"));
        var id = await Building("Apply a discount to an order");

        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new SubmitForReviewCommand(id, "x", "None.", FeatureFile: "# Final"))).Error?.Kind);
        Assert.Contains("Open:", (await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).Error!.Message);

        await FinishTasks(id);
        Assert.True((await Build(id)).CanComplete);
        Assert.Contains("asBuilt", (await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).Error!.Message);
        Assert.True((await _host.Send(new ConfirmCompletionCommand(id, "# Final", "The rate is on the line, not on the order: refunds need it."))).IsSuccess);
        Assert.StartsWith("The rate is on the line", (await Build(id)).AsBuilt);
        Assert.True(await _host.Db(db => db.OutboxMessages.AnyAsync(m => m.Type == "StatusChanged" && m.Payload.Contains("\"to\":\"Completed\""), Ct)));
    }

    [Fact]
    public async Task The_builder_says_how_the_code_differs_from_the_design_before_the_review()
    {
        var id = await Building("Apply a discount to an order");
        await FinishTasks(id);

        var refused = await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "  "));
        Assert.Equal(ErrorKind.Invalid, refused.Error?.Kind);
        Assert.Contains("asBuilt", refused.Error!.Message);
        Assert.Equal(WorkItemStatus.InBuild, (await Build(id)).Status);

        const string differences = "Two methods in place of one, because their messages differ.";
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", differences))).IsSuccess);
        Assert.Equal(differences, (await Build(id)).AsBuilt);
        var design = (await _host.Query(new GetDesignQuery(id))).Value;
        Assert.Equal(("Approach.", differences), (design.Approach, design.AsBuilt)); // the design stays as it was approved

        _host.ActAs(_dev2);
        await _host.Send(new RecordReviewVerdictCommand(id, true, null));
        _host.ActAs(_dev);
        Assert.True((await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).IsSuccess);
        Assert.Equal(differences, (await Build(id)).AsBuilt); // what was reviewed stays when completion gives nothing new
    }

    [Fact]
    public async Task A_record_of_an_earlier_submission_does_not_count_for_a_build_that_came_back()
    {
        var id = await Submitted("Apply a discount to an order");
        _host.ActAs(_dev2);
        await _host.Send(new RecordReviewVerdictCommand(id, false, "Round half up."));
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.CodeReviewBeforeCompletion, "false"));

        _host.ActAs(_dev);
        Assert.Contains("asBuilt", (await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).Error!.Message);
        Assert.True((await _host.Send(new ConfirmCompletionCommand(id, "# Final", "Rounds half up."))).IsSuccess);
        Assert.Equal("Rounds half up.", (await Build(id)).AsBuilt);
    }

    [Fact]
    public async Task Schema_changes_that_became_different_in_the_build_replace_the_unapplied_ones()
    {
        var id = await Building("Apply a discount to an order", new ProposedSchemaChange(_order, "Add Order.DiscountRate", SchemaImpact.Small));
        await FinishTasks(id);

        var unknown = await _host.Send(new SubmitForReviewCommand(id, "x", "x", [new(Guid.NewGuid(), "Add X", SchemaImpact.Small)]));
        Assert.Equal(ErrorKind.Invalid, unknown.Error?.Kind);
        Assert.Equal("Add Order.DiscountRate", Assert.Single((await Build(id)).SchemaChanges).Description);

        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "The rate is on the line.",
            [new(_order, "Add OrderLine.DiscountRate", SchemaImpact.Medium)]))).IsSuccess);
        var change = Assert.Single((await Build(id)).SchemaChanges);
        Assert.Equal(("Add OrderLine.DiscountRate", SchemaChangeStatus.Confirmed), (change.Description, change.Status));
    }

    [Fact]
    public async Task A_feature_left_in_review_when_code_review_is_turned_off_can_still_be_completed()
    {
        var id = await Submitted("Apply a discount to an order"); // sent for review while the project reviews code
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.CodeReviewBeforeCompletion, "false"));

        _host.ActAs(_dev);
        var start = await _host.Query(new ListSessionStartQuery());
        Assert.Contains(start.BuildWork, w => w.Id == id && w.Note == "code review is off now: confirm completion");
        Assert.True((await Build(id)).CanComplete);
        Assert.True((await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).IsSuccess);
    }

    [Fact]
    public async Task Ready_designs_and_my_builds_show_in_the_session_start_check()
    {
        var ready = await ReadyDesign("Print receipts");
        var building = await Building("Apply a discount to an order");

        _host.ActAs(_dev);
        var work = (await _host.Query(new ListSessionStartQuery())).BuildWork;
        Assert.Contains(work, w => w.Id == ready && w.Note!.StartsWith("ready to build"));
        Assert.Contains(work, w => w.Id == building && w.Note == "building: 0 of 2 tasks done");

        _host.ActAs(_dev2);
        Assert.DoesNotContain((await _host.Query(new ListSessionStartQuery())).BuildWork, w => w.Id == building);
    }

    [Fact]
    public async Task Agent_work_waits_for_a_human_to_confirm_completion()
    {
        var agent = await _host.AddAgent("Build Agent", BuiltInRoles.Developer);
        var id = await ReadyDesign("Apply a discount to an order");
        _host.ActAs(agent);
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        await FinishTasks(id);
        await _host.Handoff(id, "build");
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "None.", FeatureFile: "# Final"))).IsSuccess);
        _host.ActAs(_dev2);
        Assert.True((await _host.Send(new RecordReviewVerdictCommand(id, true, null))).IsSuccess);

        _host.ActAs(agent);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).Error?.Kind);
        _host.ActAs(_dev);
        var start = await _host.Query(new ListSessionStartQuery());
        Assert.Equal([id], start.AgentWorkToConfirm!.Select(w => w.Id));
        Assert.Equal([id], (await _host.Query(new GetAgentActivityQuery())).WaitingForHumanConfirmation.Select(w => w.Id));
        Assert.True((await _host.Send(new ConfirmCompletionCommand(id, "# Final"))).IsSuccess);
        Assert.Empty((await _host.Query(new GetAgentActivityQuery())).WaitingForHumanConfirmation);
    }

    [Fact]
    public async Task An_agent_completes_agent_work_from_the_queue_when_the_project_allows_it()
    {
        var agent = await _host.AddAgent("Build Agent", BuiltInRoles.Developer);
        var agents = await Reviewed("Apply a discount to an order", agent);
        var human = await Reviewed("Print receipts", _dev);

        _host.ActAs(agent);
        Assert.Empty((await _host.Query(new FindNextJobQuery())).Jobs); // off by default
        Assert.Contains(SettingKeys.AgentsCompleteFeature, (await _host.Send(new ClaimJobCommand(agents))).Error!.Message);

        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsCompleteFeature, "true"));
        _host.ActAs(_dev);
        Assert.DoesNotContain((await _host.Query(new FindNextJobQuery())).Jobs, j => j.Job == "complete"); // not a human's job

        _host.ActAs(agent);
        var job = Assert.Single((await _host.Query(new FindNextJobQuery())).Jobs); // the human's build is theirs to complete
        Assert.Equal((agents, "complete", "build"), (job.WorkItemId, job.Job, job.Skill));
        Assert.Equal("complete", (await _host.Send(new ClaimJobCommand(agents, "complete"))).Value.Job);
        Assert.True((await _host.Send(new ConfirmCompletionCommand(agents, "# Final"))).IsSuccess);
        Assert.Empty((await _host.Query(new FindNextJobQuery())).Jobs);
        Assert.NotEqual(agents, human);

        async Task<Guid> Reviewed(string title, Guid builder)
        {
            var id = await ReadyDesign(title);
            _host.ActAs(builder);
            Assert.True((await _host.Send(new ClaimJobCommand(id))).IsSuccess);
            await FinishTasks(id);
            await _host.Handoff(id, "build");
            Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "None.", FeatureFile: "# Final"))).IsSuccess);
            _host.ActAs(_dev2);
            Assert.True((await _host.Send(new RecordReviewVerdictCommand(id, true, null))).IsSuccess);
            return id;
        }
    }

    [Fact]
    public async Task Reviewed_code_that_does_not_work_with_the_rest_goes_back_to_build_and_counts_as_a_failed_review()
    {
        var id = await ReadyDesign("Apply a discount to an order");
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await FinishTasks(id);
        await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "None.", FeatureFile: "# Final"));
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new ReturnToBuildCommand(id, "Conflict."))).Error?.Kind); // not reviewed yet
        _host.ActAs(_dev2);
        await _host.Send(new RecordReviewVerdictCommand(id, true, null));

        _host.ActAs(_dev);
        Assert.True((await _host.Send(new ReturnToBuildCommand(id, "The tests fail."))).IsSuccess);
        var build = await Build(id);
        Assert.Equal((WorkItemStatus.InBuild, CodeReviewState.ChangesRequested), (build.Status, build.Review));
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Fixed.", "None.", FeatureFile: "# Final"))).IsSuccess);
    }

    [Fact]
    public async Task Humans_see_what_each_agent_works_on_and_what_it_did()
    {
        var agent = await _host.AddAgent("Build Agent", BuiltInRoles.Developer);
        _host.ActAs(_dev);
        Assert.Empty((await _host.Query(new GetAgentActivityQuery())).WaitingForHumanConfirmation);
        var id = await ReadyDesign("Apply a discount to an order");
        _host.ActAs(agent);
        await _host.Send(new ClaimJobCommand(id));

        _host.ActAs(_dev);
        var start = await _host.Query(new ListSessionStartQuery());
        var line = Assert.Single(start.AgentsAtWork!);
        Assert.Equal(id, line.Id);
        Assert.Contains("Build Agent works on it", line.Note);

        var activity = await _host.Query(new GetAgentActivityQuery());
        var report = Assert.Single(activity.Agents);
        Assert.Equal("Build Agent", report.Name);
        Assert.Equal(["developer"], report.Roles);
        Assert.Equal(id, Assert.Single(report.WorkingOn).WorkItemId);
        Assert.Contains(report.Recent, s => s.WorkItemId == id && s.To == nameof(WorkItemStatus.InBuild));

        _host.ActAs(agent); // an agent's own session start does not list the agents
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).AgentsAtWork ?? []);
    }

    [Fact]
    public async Task After_too_many_failed_reviews_agents_stop_building_and_a_human_takes_over()
    {
        var agent = await _host.AddAgent("Build Agent", BuiltInRoles.Developer);
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsMaxReviewRounds, "1"));
        var id = await ReadyDesign("Apply a discount to an order");
        _host.ActAs(agent);
        await _host.Send(new ClaimJobCommand(id));
        await FinishTasks(id);
        await _host.Handoff(id, "build");
        await _host.Send(new SubmitForReviewCommand(id, "Tests pass.", "None.", FeatureFile: "# Final"));
        _host.ActAs(_dev2);
        Assert.True((await _host.Send(new RecordReviewVerdictCommand(id, false, "Rounding is wrong."))).IsSuccess);

        _host.ActAs(agent);
        var refused = await _host.Send(new ClaimJobCommand(id));
        Assert.Equal(ErrorKind.Denied, refused.Error?.Kind);
        Assert.Contains(SettingKeys.AgentsMaxReviewRounds, refused.Error!.Message);
        Assert.DoesNotContain(id, (await _host.Query(new FindNextJobQuery())).Jobs.Select(j => j.WorkItemId));

        _host.ActAs(_dev);
        Assert.Equal([id], (await _host.Query(new ListSessionStartQuery())).EscalatedFromAgents!.Select(w => w.Id));
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
    }

    [Fact]
    public async Task Next_job_puts_reviews_before_builds_and_leaves_out_your_own_code()
    {
        var built = await Submitted("Apply a discount to an order"); // built by the first developer
        var ready = await ReadyDesign("Print a receipt");

        _host.ActAs(_dev);
        Assert.DoesNotContain(built, (await _host.Query(new FindNextJobQuery())).Jobs.Select(j => j.WorkItemId));
        _host.ActAs(_dev2);
        var jobs = (await _host.Query(new FindNextJobQuery())).Jobs;
        Assert.Equal([(built, "review", "review"), (ready, "build", "build")], jobs.Select(j => (j.WorkItemId, j.Job, j.Skill)));
    }

    [Fact]
    public async Task An_agent_may_not_decide_about_the_core_system_unless_the_project_allows_it()
    {
        var agent = await _host.AddAgent("Analysis Agent", BuiltInRoles.Developer);
        _host.ActAs(agent);
        var refused = await _host.Send(new SaveAnalysisCommand(Guid.NewGuid(), [new RequirementInput(RequirementKind.Functional, "X.")],
            _order, [_order], [], [], Difficulty.Medium, 0.9, "Reasons.", TouchesCoreSystem: true));

        Assert.Equal(ErrorKind.Invalid, refused.Error?.Kind);
        Assert.Contains(SettingKeys.AgentsConfirmAnalysis, refused.Error!.Message);
    }

    [Fact]
    public async Task In_solo_mode_the_code_is_still_reviewed()
    {
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo));
        var settings = await _host.Db(db => db.LoadSettingsAsync(_host.ProjectId, Ct));

        Assert.True(settings.CodeReviewBeforeCompletion);
        Assert.False(settings.DesignReviewBeforeBuild);
    }

    [Fact]
    public async Task When_the_builder_is_the_only_developer_their_fresh_agent_reviews_the_code()
    {
        var id = await Submitted("Apply a discount to an order");
        Assert.False((await Build(id)).ReviewByFreshAgent); // other developers can review it

        _host.ActAs(_owner);
        foreach (var (person, role) in new[] { (_dev2, BuiltInRoles.Developer), (_senior, BuiltInRoles.SeniorDeveloper) })
        {
            await _host.Send(new AssignRoleCommand(person, BuiltInRoles.Stakeholder)); // a person keeps at least one role
            Assert.True((await _host.Send(new RemoveRoleCommand(person, role))).IsSuccess);
        }

        _host.ActAs(_dev);
        Assert.True((await Build(id)).ReviewByFreshAgent);
        var waiting = Assert.Single((await _host.Query(new ListSessionStartQuery())).CodeReviewsWaiting);
        Assert.Equal(id, waiting.Id);
        Assert.Contains("fresh agent", waiting.Note);
        Assert.Equal("review", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.True((await _host.Send(new RecordReviewVerdictCommand(id, true, null))).IsSuccess);
        Assert.Equal(CodeReviewState.Passed, (await Build(id)).Review);
    }

    // ---- Helpers ----

    private async Task<Guid> ReadyDesign(string title, params ProposedSchemaChange[] changes)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SaveDraftCommand(id, $"# {title}"));
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new RecordFeatureFileCommand(id, "docs/features/todo/discount.md"));
        await _host.Send(new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")],
            _order, [_order], changes, [], Difficulty.Medium, 0.1, "Reasons."));
        await _host.Send(new ConfirmAnalysisCommand(id, null));
        _host.ActAs(_author);
        await _host.Send(new SetPrioritiesCommand([new(id, 1)]));
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new SaveDesignCommand(id, "Approach.", ["Store the rate", "Apply it in the total"], null));
        _host.ActAs(_senior);
        var reviewed = await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null));
        Assert.Equal(DesignState.Ready, reviewed.Value);
        return id;
    }

    /// <summary>A build claimed by the first developer. Leaves the developer acting.</summary>
    private async Task<Guid> Building(string title, params ProposedSchemaChange[] changes)
    {
        var id = await ReadyDesign(title, changes);
        _host.ActAs(_dev);
        Assert.Equal("build", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        return id;
    }

    private async Task FinishTasks(Guid id)
    {
        foreach (var task in (await Build(id)).Tasks)
            await _host.Send(new UpdateTaskCommand(id, task.Id, WorkItemTaskStatus.Done));
    }

    /// <summary>Built by the first developer and sent for review. Leaves the developer acting.</summary>
    private async Task<Guid> Submitted(string title, params ProposedSchemaChange[] changes)
    {
        var id = await Building(title, changes);
        await FinishTasks(id);
        Assert.True((await _host.Send(new SubmitForReviewCommand(id, "Done.", "None.", FeatureFile: "# Final"))).IsSuccess);
        return id;
    }

    private async Task<BuildView> Build(Guid id) => (await _host.Query(new GetBuildQuery(id))).Value;
}
