using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Bugs.Commands.ReportBug;
using Fdd.Core.Features.Build.Commands.SubmitForReview;
using Fdd.Core.Features.Build.Commands.UpdateTask;
using Fdd.Core.Features.Build.Queries.GetBuild;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Design.Commands.ReviewDesign;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.FeatureSets.Commands.CreateFeatureSet;
using Fdd.Core.Features.FeatureSets.Commands.PlaceFeatures;
using Fdd.Core.Features.FeatureSets.Commands.PlanFeatureSet;
using Fdd.Core.Features.FeatureSets.Commands.RemoveFeatureSet;
using Fdd.Core.Features.FeatureSets.Commands.UpdateFeatureSet;
using Fdd.Core.Features.FeatureSets.Queries.GetProgress;
using Fdd.Core.Features.Planning.Commands.SetPriorities;
using Fdd.Core.Features.Review.Commands.ConfirmCompletion;
using Fdd.Core.Features.Review.Commands.RecordReviewVerdict;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Settings;

namespace Fdd.Core.Tests.Features.FeatureSets;

/// <summary>FDD's features list, plan by feature and progress report: feature sets, milestones and the parking lot.</summary>
public sealed class FeatureSetTests : IAsyncLifetime
{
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
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam)); // design and code review on
        _host.ActAs(_dev);
        _order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_feature_moves_through_the_six_milestones_with_fdds_weights()
    {
        var id = await Accepted("Apply a discount to an order");
        await AssertProgress(id, 1, FddMilestone.Design);              // domain walkthrough

        await Designed(id);
        await AssertProgress(id, 41, FddMilestone.DesignInspection);   // + design, waiting for its review

        _host.ActAs(_senior);
        await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null));
        await AssertProgress(id, 44, FddMilestone.Code);               // + design inspection

        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        foreach (var task in (await _host.Query(new GetBuildQuery(id))).Value.Tasks)
            await _host.Send(new UpdateTaskCommand(id, task.Id, WorkItemTaskStatus.Done));
        var building = Feature(await Report(details: true), id);
        Assert.Equal((44, 2, 2), (building.Percent, building.TasksDone, building.TasksTotal)); // milestones count, not tasks

        await _host.Send(new SubmitForReviewCommand(id, "Done.", "None."));
        await AssertProgress(id, 89, FddMilestone.CodeInspection);     // + code

        _host.ActAs(_dev2);
        await _host.Send(new RecordReviewVerdictCommand(id, true, null));
        await AssertProgress(id, 99, FddMilestone.PromoteToBuild);     // + code inspection: the review passed
        _host.ActAs(_dev);
        await _host.Send(new ConfirmCompletionCommand(id, "# Final"));
        var done = Feature(await Report(details: true), id);
        Assert.Equal((100, (FddMilestone?)null), (done.Percent, done.Next));
        Assert.Equal(Enum.GetValues<FddMilestone>(), done.Reached.Keys.Order());
        Assert.All(done.Reached.Values, at => Assert.NotNull(at));
    }

    [Fact]
    public async Task Without_reviews_the_inspections_are_left_out_and_the_other_weights_scale_to_100()
    {
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo)); // no design review
        await _host.Send(new ChangeSettingCommand(SettingKeys.CodeReviewBeforeCompletion, "false"));
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand("Apply a discount to an order", ""))).Value;
        await _host.Send(new SaveDraftCommand(id, "# Apply a discount to an order"));
        await _host.Send(new SubmitFeatureCommand(id, []));
        await AssertProgress(id, 1, FddMilestone.Design);              // 1 of 87

        await Designed(id);
        await AssertProgress(id, 47, FddMilestone.Code);               // 41 of 87; no design inspection to wait for

        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        foreach (var task in (await _host.Query(new GetBuildQuery(id))).Value.Tasks)
            await _host.Send(new UpdateTaskCommand(id, task.Id, WorkItemTaskStatus.Done));
        await AssertProgress(id, 98, FddMilestone.PromoteToBuild);     // 86 of 87; every task done, no review

        await _host.Send(new ConfirmCompletionCommand(id, "# Final", "None."));
        var done = Feature(await Report(details: true), id);
        Assert.Equal((100, (FddMilestone?)null), (done.Percent, done.Next));
        Assert.DoesNotContain(FddMilestone.DesignInspection, done.Reached.Keys); // left out, not "reached"
        Assert.DoesNotContain(FddMilestone.CodeInspection, done.Reached.Keys);
    }

    [Fact]
    public async Task The_parking_lot_groups_sets_by_subject_area_and_averages_their_features()
    {
        _host.ActAs(_owner);
        var selling = (await _host.Send(new CreateFeatureSetCommand("Selling a product", "Sales"))).Value;
        var returns = (await _host.Send(new CreateFeatureSetCommand("Handling a return", "Sales"))).Value;
        var stock = (await _host.Send(new CreateFeatureSetCommand("Counting stock", null))).Value;
        var a = await Accepted("Calculate the total of a sale");
        var b = await Accepted("Print a receipt for a sale");
        await Designed(b);
        var loose = await Accepted("Export the orders of a month");
        _host.ActAs(_owner);
        Assert.True((await _host.Send(new PlaceFeaturesCommand(selling, [a, b]))).IsSuccess);

        var report = await Report();

        Assert.Null(report.FeatureDetails); // the parking lot alone, unless details are asked for
        // Not started: nothing past the domain walkthrough (a and loose); in progress: designed (b).
        Assert.Equal((3, 0, 1, 2, 0), (report.Features, report.Completed, report.InProgress, report.NotStarted, report.Proposed));
        Assert.Equal(14, report.Percent); // (1 + 41 + 1) / 3
        Assert.Equal(["Sales", null], report.SubjectAreas.Select(s => s.Name));
        var sales = report.SubjectAreas[0];
        Assert.Equal(21, sales.Percent); // (1 + 41) / 2: only Selling a product has features
        Assert.Equal(["Handling a return", "Selling a product"], sales.Sets.Select(s => s.Name));
        var sellingBox = sales.Sets.Single(s => s.Id == selling);
        Assert.Equal((21, 2, ParkingLotState.InProgress), (sellingBox.Percent, sellingBox.Features, sellingBox.State));
        Assert.Equal(ParkingLotState.Empty, sales.Sets.Single(s => s.Id == returns).State);
        var noArea = report.SubjectAreas[1].Sets;
        Assert.Equal(["Counting stock", "(no feature set)"], noArea.Select(s => s.Name));
        Assert.Equal((null, 1), (noArea[1].Id, noArea[1].Features));
        Assert.Equal(stock, noArea[0].Id);
        _ = loose;
    }

    [Fact]
    public async Task Proposals_are_counted_apart_and_change_no_percentage()
    {
        _host.ActAs(_owner);
        var set = (await _host.Send(new CreateFeatureSetCommand("Selling a product", null))).Value;
        var approved = await Accepted("Calculate the total of a sale");
        _host.ActAs(_author);
        var draft = (await _host.Send(new CreateFeatureCommand("Print a receipt for a sale", ""))).Value;
        var waiting = (await _host.Send(new CreateFeatureCommand("Email a receipt", ""))).Value;
        await _host.Send(new SaveDraftCommand(waiting, "# Email a receipt"));
        await _host.Send(new SubmitFeatureCommand(waiting, [ApproverRef.Person(_approver)]));
        _host.ActAs(_owner);
        Assert.True((await _host.Send(new PlaceFeaturesCommand(set, [approved, draft]))).IsSuccess); // a draft can be grouped early

        var report = await Report(details: true);

        Assert.Equal((1, 1, 2), (report.Features, report.Percent, report.Proposed));
        Assert.Equal(approved, Assert.Single(report.FeatureDetails!).Id);
        var box = Box(report, set);
        Assert.Equal((1, 1, ParkingLotState.NotStarted), (box.Features, box.Proposed, box.State)); // approved, nobody designs it yet
        var unplaced = report.SubjectAreas.SelectMany(a => a.Sets).Single(s => s.Id is null);
        Assert.Equal((0, 1, ParkingLotState.Empty), (unplaced.Features, unplaced.Proposed, unplaced.State));
    }

    [Fact]
    public async Task A_planned_set_whose_month_is_over_is_late_until_it_is_finished()
    {
        _host.ActAs(_owner);
        var set = (await _host.Send(new CreateFeatureSetCommand("Selling a product", "Sales"))).Value;
        var a = await Accepted("Calculate the total of a sale");
        _host.ActAs(_owner);
        await _host.Send(new PlaceFeaturesCommand(set, [a]));
        var march = new DateOnly(2026, 11, 1); // the test clock is 2026-11-19
        Assert.True((await _host.Send(new PlanFeatureSetCommand(set, _dev, march))).IsSuccess);

        var during = Box(await Report(), set);
        Assert.Equal(("Dana Developer", "2026-11", ParkingLotState.NotStarted), (during.ChiefProgrammer, during.PlannedFinish, during.State));

        _host.Clock.Now = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var after = await Report();
        Assert.Equal((ParkingLotState.Late, 1), (Box(after, set).State, after.LateSets));
    }

    [Fact]
    public async Task Only_developers_are_chief_programmers()
    {
        _host.ActAs(_owner);
        var set = (await _host.Send(new CreateFeatureSetCommand("Selling a product", null))).Value;

        var stakeholder = await _host.Send(new PlanFeatureSetCommand(set, _author, null));

        Assert.Equal(ErrorKind.Invalid, stakeholder.Error!.Kind);
        Assert.True((await _host.Send(new PlanFeatureSetCommand(set, _senior, null))).IsSuccess);
    }

    [Fact]
    public async Task Project_owners_and_senior_developers_shape_the_list_and_others_cannot()
    {
        _host.ActAs(_dev);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new CreateFeatureSetCommand("Selling a product", null))).Error!.Kind);
        _host.ActAs(_author);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new CreateFeatureSetCommand("Selling a product", null))).Error!.Kind);

        _host.ActAs(_senior);
        var set = await _host.Send(new CreateFeatureSetCommand("Selling a product", null));
        Assert.True(set.IsSuccess);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new CreateFeatureSetCommand(" Selling a product ", null))).Error!.Kind);
        Assert.True((await _host.Send(new UpdateFeatureSetCommand(set.Value, "Selling products", "Sales"))).IsSuccess);
        Assert.Equal(("Selling products", "Sales"), (Box(await Report(), set.Value).Name, (await Report()).SubjectAreas[0].Name));
    }

    [Fact]
    public async Task Bugs_and_finished_features_are_not_moved_and_nothing_is_placed_when_one_fails()
    {
        _host.ActAs(_owner);
        var set = (await _host.Send(new CreateFeatureSetCommand("Selling a product", null))).Value;
        var feature = await Accepted("Calculate the total of a sale");
        _host.ActAs(_author);
        var bug = (await _host.Send(new ReportBugCommand("Total is wrong", "Off by one.", "# Bug", Severity.Minor, null, null, null))).Value;

        _host.ActAs(_owner);
        var refused = await _host.Send(new PlaceFeaturesCommand(set, [feature, bug]));

        Assert.Equal(ErrorKind.Invalid, refused.Error!.Kind);
        Assert.Contains("bug", refused.Error.Message);
        Assert.Equal(0, Box(await Report(), set).Features); // the feature was not placed either
    }

    [Fact]
    public async Task Only_an_empty_set_is_removed()
    {
        _host.ActAs(_owner);
        var set = (await _host.Send(new CreateFeatureSetCommand("Selling a product", null))).Value;
        var feature = await Accepted("Calculate the total of a sale");
        _host.ActAs(_owner);
        await _host.Send(new PlaceFeaturesCommand(set, [feature]));

        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new RemoveFeatureSetCommand(set))).Error!.Kind);
        await _host.Send(new PlaceFeaturesCommand(null, [feature]));
        Assert.True((await _host.Send(new RemoveFeatureSetCommand(set))).IsSuccess);
        Assert.DoesNotContain((await Report()).SubjectAreas.SelectMany(a => a.Sets), s => s.Id == set);
    }

    [Fact]
    public async Task One_sets_report_lists_its_features_and_an_unknown_set_is_not_found()
    {
        _host.ActAs(_owner);
        var set = (await _host.Send(new CreateFeatureSetCommand("Selling a product", null))).Value;
        var feature = await Accepted("Calculate the total of a sale");
        await Accepted("Export the orders of a month");
        _host.ActAs(_owner);
        await _host.Send(new PlaceFeaturesCommand(set, [feature]));

        var report = (await _host.Query(new GetProgressQuery(set))).Value;

        Assert.Equal(feature, Assert.Single(report.FeatureDetails!).Id);
        Assert.Equal("Selling a product", report.FeatureDetails![0].FeatureSet);
        Assert.Equal(ErrorKind.NotFound, (await _host.Query(new GetProgressQuery(Guid.NewGuid()))).Error!.Kind);
    }

    [Fact]
    public async Task The_project_owner_is_shown_approved_features_in_no_feature_set_until_they_are_placed()
    {
        var feature = await Accepted("Calculate the total of a sale");
        _host.ActAs(_owner);
        Assert.Contains((await _host.Query(new ListSessionStartQuery())).NotInAFeatureSet, w => w.Id == feature);

        var set = (await _host.Send(new CreateFeatureSetCommand("Selling a product", null))).Value;
        await _host.Send(new PlaceFeaturesCommand(set, [feature]));

        Assert.Empty((await _host.Query(new ListSessionStartQuery())).NotInAFeatureSet);
    }

    [Fact]
    public async Task A_feature_accepted_without_an_approval_has_the_date_it_was_accepted()
    {
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo));
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand("Calculate the total of a sale", ""))).Value;
        await _host.Send(new SaveDraftCommand(id, "# Calculate the total of a sale"));
        await _host.Send(new SubmitFeatureCommand(id, []));

        var reached = Feature(await Report(details: true), id).Reached;

        Assert.NotNull(reached[FddMilestone.DomainWalkthrough]);
    }

    private async Task<ProgressReport> Report(bool details = false) => (await _host.Query(new GetProgressQuery(null, details))).Value;

    private static FeatureProgressView Feature(ProgressReport report, Guid id) => report.FeatureDetails!.Single(f => f.Id == id);

    private static FeatureSetProgress Box(ProgressReport report, Guid set) => report.SubjectAreas.SelectMany(a => a.Sets).Single(s => s.Id == set);

    private async Task AssertProgress(Guid id, int percent, FddMilestone next)
    {
        var feature = Feature(await Report(details: true), id);
        Assert.Equal((percent, (FddMilestone?)next), (feature.Percent, feature.Next));
    }

    /// <summary>Created, submitted and approved. Leaves the approver acting.</summary>
    private async Task<Guid> Accepted(string title)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SaveDraftCommand(id, $"# {title}"));
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        return id;
    }

    /// <summary>Analyzed, prioritized and designed; the design waits for its review. Leaves the developer acting.</summary>
    private async Task Designed(Guid id)
    {
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new RecordFeatureFileCommand(id, $"docs/features/todo/f-{id:N}.md"));
        await _host.Send(new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")],
            _order, [_order], [], [], Difficulty.Medium, 0.1, "Reasons."));
        await _host.Send(new ConfirmAnalysisCommand(id, null));
        _host.ActAs(_author);
        await _host.Send(new SetPrioritiesCommand([new(id, 1)]));
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        Assert.True((await _host.Send(new SaveDesignCommand(id, "Approach.", ["Store it", "Use it"], null))).IsSuccess);
    }
}
