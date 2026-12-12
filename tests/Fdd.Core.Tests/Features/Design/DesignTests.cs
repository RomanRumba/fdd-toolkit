using Fdd.Core.Features.WorkItems.Commands.UpdateFeature;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Design.Commands.ReviewDesign;
using Fdd.Core.Features.Design.Commands.SaveDesign;
using Fdd.Core.Features.Design.Queries.GetDesign;
using Fdd.Core.Features.Planning.Commands.SetPriorities;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Features.Design;

public sealed class DesignTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] Tasks = ["Add DiscountRate to Order", "Apply the discount in the total", "Tests for discounts"];

    private CoreTestHost _host = null!;
    private Guid _owner, _author, _approver, _dev, _senior, _senior2, _order;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _senior = await _host.AddPerson("Chris Senior", BuiltInRoles.SeniorDeveloper);
        _senior2 = await _host.AddPerson("Robin Senior", BuiltInRoles.SeniorDeveloper);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam)); // design review on, self-approval blocked
        _host.ActAs(_dev);
        _order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task An_analyzed_feature_is_ready_to_design_without_a_priority_and_prioritized_ones_come_first()
    {
        var unordered = await AnalyzedFeature("Apply a discount to an order");
        var first = await AnalyzedFeature("Print the receipt");
        await Prioritize(first, 1);

        _host.ActAs(_senior);
        var ready = (await _host.Query(new ListSessionStartQuery())).ReadyForDesign;
        Assert.Equal([first, unordered], ready.Select(w => w.Id));
        Assert.Equal(["priority 1", null], ready.Select(w => w.Note));

        var claimed = await _host.Send(new ClaimJobCommand(unordered));
        Assert.True(claimed.IsSuccess, claimed.ToString());
        Assert.Equal("design", claimed.Value.Job);
    }

    [Fact]
    public async Task Saving_a_design_records_the_tasks_and_asks_a_senior_developer_to_review()
    {
        var id = await PlannedFeature("Apply a discount to an order");
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));

        var saved = await _host.Send(new SaveDesignCommand(id, "Store the rate on Order; compute in OrderTotals.", Tasks, null));

        Assert.True(saved.IsSuccess, saved.ToString());
        Assert.Equal((WorkItemStatus.InDesign, 3, true), (saved.Value.Status, saved.Value.Tasks, saved.Value.ReviewRequired));
        var design = await Design(id);
        Assert.Equal(DesignState.WaitingForReview, design.State);
        Assert.Equal(Tasks, design.Tasks.Select(t => t.Title));
        Assert.All(design.Tasks, t => Assert.Equal(WorkItemTaskStatus.Todo, t.Status));
        Assert.Equal("Store the rate on Order; compute in OrderTotals.", design.Approach);
        Assert.True(await _host.Db(db => db.OutboxMessages.AnyAsync(m => m.Type == "DesignReviewRequested", Ct)));

        _host.ActAs(_senior);
        Assert.Equal([id], (await _host.Query(new ListSessionStartQuery())).DesignReviewsWaiting.Select(w => w.Id));
    }

    [Fact]
    public async Task Another_senior_developer_approves_and_the_design_is_ready_for_build()
    {
        var id = await Designed("Apply a discount to an order", by: _senior);

        _host.ActAs(_senior);
        var own = await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null));
        Assert.Equal(ErrorKind.Denied, own.Error?.Kind);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).DesignReviewsWaiting); // not shown to the designer

        _host.ActAs(_senior2);
        var approved = await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null));
        Assert.Equal(DesignState.Ready, approved.Value);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null))).Error?.Kind);
    }

    [Fact]
    public async Task Only_senior_developers_review_designs()
    {
        var id = await Designed("Apply a discount to an order", by: _senior);
        _host.ActAs(_dev);

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null))).Error?.Kind);
    }

    [Fact]
    public async Task Changes_requested_go_back_to_the_designer_and_a_new_design_is_reviewed_again()
    {
        var id = await Designed("Apply a discount to an order", by: _dev);
        _host.ActAs(_senior);

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Rejected, " "))).Error?.Kind);
        var sentBack = await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Rejected, "Compute the total in one place."));
        Assert.Equal(DesignState.ChangesRequested, sentBack.Value);

        _host.ActAs(_dev);
        var waiting = Assert.Single((await _host.Query(new ListSessionStartQuery())).YourDesignsWithChangesRequested);
        Assert.Contains("one place", waiting.Note);

        _host.Clock.Now = _host.Clock.Now.AddHours(1);
        await _host.Send(new SaveDesignCommand(id, "Compute in OrderTotals only.", Tasks, null));
        Assert.Equal(DesignState.WaitingForReview, (await Design(id)).State);
        _host.ActAs(_senior);
        Assert.Equal(DesignState.Ready, (await _host.Send(new ReviewDesignCommand(id, ApprovalDecision.Approved, null))).Value);
    }

    [Fact]
    public async Task Without_design_review_a_design_is_ready_at_once_unless_it_touches_the_core()
    {
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.DesignReviewBeforeBuild, "false"));

        var plain = await Designed("Print receipts", by: _dev);
        var core = await Designed("Change how totals are stored", by: _dev, likelihood: 0.9);

        Assert.Equal(DesignState.Ready, (await Design(plain)).State);
        Assert.Equal(DesignState.WaitingForReview, (await Design(core)).State);
    }

    [Fact]
    public async Task In_solo_mode_a_design_needs_no_review()
    {
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo));
        var id = await PlannedFeature("Apply a discount to an order");

        _host.ActAs(_senior);
        await _host.Send(new ClaimJobCommand(id));
        Assert.False((await _host.Send(new SaveDesignCommand(id, "Approach.", Tasks, null))).Value.ReviewRequired);
        Assert.Equal(DesignState.Ready, (await Design(id)).State);
    }

    [Fact]
    public async Task An_update_after_analysis_proposes_its_confirmed_schema_changes_again()
    {
        var id = await PlannedFeature("Apply a discount to an order", new ProposedSchemaChange(_order, "Add Order.Discount", SchemaImpact.Small));
        Assert.Equal(SchemaChangeStatus.Confirmed, await _host.Db(db => db.SchemaChanges.Where(s => s.WorkItemId == id).Select(s => s.Status).SingleAsync(Ct)));

        _host.ActAs(_author);
        Assert.True((await _host.Send(new UpdateFeatureCommand(id, "# Apply a discount\n\nAlso to refunds."))).IsSuccess);

        Assert.Equal(SchemaChangeStatus.Pending, await _host.Db(db => db.SchemaChanges.Where(s => s.WorkItemId == id).Select(s => s.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task A_design_can_refine_the_schema_changes_of_the_analysis()
    {
        var id = await PlannedFeature("Apply a discount to an order", new ProposedSchemaChange(_order, "Add Order.Discount", SchemaImpact.Small));
        _host.ActAs(_dev);

        await _host.Send(new SaveDesignCommand(id, "Approach.", Tasks,
            [new ProposedSchemaChange(_order, "Add Order.DiscountRate decimal(5,2)", SchemaImpact.Small)]));

        var change = Assert.Single((await Design(id)).SchemaChanges);
        Assert.Equal(("Add Order.DiscountRate decimal(5,2)", SchemaChangeStatus.Confirmed), (change.Description, change.Status));
    }

    [Fact]
    public async Task Bad_designs_and_unready_features_are_refused()
    {
        var id = await PlannedFeature("Apply a discount to an order");
        _host.ActAs(_dev);

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SaveDesignCommand(id, "Approach.", [], null))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SaveDesignCommand(id, " ", Tasks, null))).Error?.Kind);

        _host.ActAs(_author);
        var draft = (await _host.Send(new CreateFeatureCommand("Print receipts", ""))).Value;
        _host.ActAs(_dev);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new SaveDesignCommand(draft, "Approach.", Tasks, null))).Error?.Kind);
    }

    [Fact]
    public async Task Planned_features_wait_for_design_in_priority_order()
    {
        var second = await PlannedFeature("Print receipts", priority: 2);
        var first = await PlannedFeature("Apply a discount to an order", priority: 1);

        _host.ActAs(_dev);
        Assert.Equal([first, second], (await _host.Query(new ListSessionStartQuery())).ReadyForDesign.Select(w => w.Id));

        await _host.Send(new ClaimJobCommand(first));
        _host.ActAs(_senior);
        Assert.Equal([second], (await _host.Query(new ListSessionStartQuery())).ReadyForDesign.Select(w => w.Id));
    }

    // ---- Helpers ----

    private async Task<Guid> AnalyzedFeature(string title, double likelihood = 0.1, params ProposedSchemaChange[] changes)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        var saved = await _host.Send(new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")],
            _order, [_order], changes, [], Difficulty.Medium, likelihood, "Reasons."));
        Assert.True(saved.IsSuccess, saved.ToString());
        await _host.Send(new ConfirmAnalysisCommand(id, null));
        return id;
    }

    private async Task Prioritize(Guid id, int priority)
    {
        _host.ActAs(_author);
        Assert.True((await _host.Send(new SetPrioritiesCommand([new(id, priority)]))).IsSuccess);
    }

    private async Task<Guid> PlannedFeature(string title, params ProposedSchemaChange[] changes) => await PlannedFeature(title, 1, 0.1, changes);

    private async Task<Guid> PlannedFeature(string title, int priority, double likelihood = 0.1, params ProposedSchemaChange[] changes)
    {
        var id = await AnalyzedFeature(title, likelihood, changes);
        await Prioritize(id, priority);
        return id;
    }

    private async Task<Guid> Designed(string title, Guid by, double likelihood = 0.1)
    {
        var id = await PlannedFeature(title, 1, likelihood);
        _host.ActAs(by);
        var saved = await _host.Send(new SaveDesignCommand(id, "Approach.", Tasks, null));
        Assert.True(saved.IsSuccess, saved.ToString());
        return id;
    }

    private async Task<DesignView> Design(Guid id) => (await _host.Query(new GetDesignQuery(id))).Value;
}
