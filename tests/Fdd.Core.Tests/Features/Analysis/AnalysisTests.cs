using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Analysis.Commands.SetCoreFlag;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Classes.Commands.ImportDomainModel;
using Fdd.Core.Features.Schema.Commands.MarkApplied;
using Fdd.Core.Features.Schema.Queries.ListSchemaChanges;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.ListComments;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Features.Analysis;

public sealed class AnalysisTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CoreTestHost _host = null!;
    private Guid _owner, _author, _approver, _dev, _dev2, _dba;
    private Guid _order, _customer, _product;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _dev2 = await _host.AddPerson("Eli Developer", BuiltInRoles.Developer);
        _dba = await _host.AddPerson("Kim Dba", BuiltInRoles.DbaAdmin);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam)); // confirm analysis results: on

        _host.ActAs(_dev);
        await _host.Send(new ImportDomainModelCommand("classDiagram\n  Customer --> Order\n  Order --> Product"));
        _order = await ClassId("Order");
        _customer = await ClassId("Customer");
        _product = await ClassId("Product");
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task An_analysis_waits_for_confirmation_and_leaves_the_queue()
    {
        var id = await ClaimedFeature("Apply a discount to an order");

        var saved = await Save(id, Change(_order, SchemaImpact.Small), Change(_customer, SchemaImpact.Medium));

        Assert.True(saved.IsSuccess, saved.ToString());
        Assert.Equal((WorkItemStatus.Accepted, SchemaImpact.Medium, true), (saved.Value.Status, saved.Value.SchemaImpact, saved.Value.AwaitingConfirmation));
        var analysis = await Analysis(id);
        Assert.Equal(_order, analysis.Owner!.Id);
        Assert.Equal(["Customer", "Order"], analysis.TouchedClasses.Select(c => c.Name));
        Assert.Equal(2, analysis.Requirements.Count);
        Assert.All(analysis.SchemaChanges, c => Assert.Equal(SchemaChangeStatus.Pending, c.Status));

        var start = await _host.Query(new ListSessionStartQuery());
        Assert.DoesNotContain(start.WaitingForAnalysis, w => w.Id == id);
        Assert.Contains(start.AnalysesToConfirm, w => w.Id == id);
        Assert.Empty(start.YourClaims);
    }

    [Fact]
    public async Task Confirming_analyzes_the_feature_and_confirms_its_schema_changes()
    {
        var id = await ClaimedFeature("Apply a discount to an order");
        await Save(id, Change(_order, SchemaImpact.Small));

        _host.ActAs(_dev2); // any developer can confirm
        var confirmed = await _host.Send(new ConfirmAnalysisCommand(id, null));

        Assert.True(confirmed.IsSuccess, confirmed.ToString());
        var analysis = await Analysis(id);
        Assert.Equal((WorkItemStatus.Analyzed, false), (analysis.Status, analysis.AwaitingConfirmation));
        Assert.Equal(SchemaChangeStatus.Confirmed, Assert.Single(analysis.SchemaChanges).Status);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new ConfirmAnalysisCommand(id, null))).Error?.Kind);
    }

    [Fact]
    public async Task Without_required_confirmation_the_feature_is_analyzed_at_once()
    {
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.ConfirmAnalysisResults, "false"));
        var id = await ClaimedFeature("Apply a discount to an order");

        var saved = await Save(id, Change(_order, SchemaImpact.Small));

        Assert.Equal((WorkItemStatus.Analyzed, false), (saved.Value.Status, saved.Value.AwaitingConfirmation));
        Assert.Equal(SchemaChangeStatus.Confirmed, Assert.Single((await Analysis(id)).SchemaChanges).Status);
    }

    [Fact]
    public async Task An_unsure_core_estimate_is_decided_in_one_confirmation_even_without_required_confirmation()
    {
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.ConfirmAnalysisResults, "false"));
        var id = await ClaimedFeature("Apply a discount to an order");

        var saved = await Save(id, likelihood: 0.5);

        Assert.Equal((CoreOutcome.NeedsConfirmation, true), (saved.Value.Core, saved.Value.AwaitingConfirmation));
        _host.ActAs(_dev);
        Assert.Contains((await _host.Query(new ListSessionStartQuery())).AnalysesToConfirm,
            w => w.Id == id && w.Note == "also decide whether it touches the core system");
        Assert.True((await _host.Send(new ConfirmAnalysisCommand(id, true))).IsSuccess);
        Assert.Equal(WorkItemStatus.Analyzed, (await _host.Query(new GetWorkItemQuery(id))).Value.Status);
    }

    [Fact]
    public async Task A_core_decision_given_with_the_analysis_needs_no_confirmation_step()
    {
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.ConfirmAnalysisResults, "false"));
        var id = await ClaimedFeature("Apply a discount to an order");

        var saved = await _host.Send(Analysis(id, Requirements(), _order, [_order], [], likelihood: 0.5) with { TouchesCoreSystem = false });

        Assert.Equal((WorkItemStatus.Analyzed, CoreOutcome.Cleared, false), (saved.Value.Status, saved.Value.Core, saved.Value.AwaitingConfirmation));
    }

    [Theory]
    [InlineData(0.8, CoreOutcome.Flagged, true, false)]
    [InlineData(0.7, CoreOutcome.Flagged, true, false)]
    [InlineData(0.2, CoreOutcome.Cleared, false, false)]
    [InlineData(0.5, CoreOutcome.NeedsConfirmation, false, true)]
    public async Task The_core_likelihood_is_judged_against_the_cutoffs(double likelihood, CoreOutcome outcome, bool touches, bool needsConfirmation)
    {
        var id = await ClaimedFeature("Apply a discount to an order");

        var saved = await Save(id, likelihood: likelihood);

        Assert.Equal(outcome, saved.Value.Core);
        var core = (await Analysis(id)).Core;
        Assert.Equal((touches, needsConfirmation, likelihood), (core.TouchesCoreSystem, core.NeedsConfirmation, core.Likelihood));
        Assert.Equal(touches, await _host.Db(db => db.OutboxMessages.AnyAsync(m => m.Type == "CoreFeatureFlagged", Ct)));
    }

    [Fact]
    public async Task Between_the_cutoffs_confirmation_needs_a_core_decision()
    {
        var id = await ClaimedFeature("Apply a discount to an order");
        await Save(id, likelihood: 0.5);

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new ConfirmAnalysisCommand(id, null))).Error?.Kind);
        Assert.True((await _host.Send(new ConfirmAnalysisCommand(id, true))).IsSuccess);

        var core = (await Analysis(id)).Core;
        Assert.Equal((true, false), (core.TouchesCoreSystem, core.NeedsConfirmation));
    }

    [Fact]
    public async Task Messages_read_the_same_whatever_the_machine_culture()
    {
        var id = await ClaimedFeature("Apply a discount to an order");
        await Save(id, likelihood: 0.35);
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("is-IS"); // decimal comma
        try
        {
            var refused = await _host.Send(new ConfirmAnalysisCommand(id, null));
            Assert.Contains("(0.35)", refused.Error!.Message);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Overriding_the_core_flag_keeps_the_score_and_records_why()
    {
        var id = await ClaimedFeature("Apply a discount to an order");
        await Save(id, likelihood: 0.1);

        Assert.True((await _host.Send(new SetCoreFlagCommand(id, true, "Discounts feed the invoicing engine."))).IsSuccess);

        var core = (await Analysis(id)).Core;
        Assert.Equal((true, 0.1), (core.TouchesCoreSystem, core.Likelihood));
        var comment = Assert.Single((await _host.Query(new ListCommentsQuery(id))).Value);
        Assert.Contains("invoicing engine", comment.Body);
        Assert.Equal("Dana Developer", comment.Author);
    }

    [Fact]
    public async Task Analyzing_again_replaces_the_earlier_analysis()
    {
        var id = await ClaimedFeature("Apply a discount to an order");
        await Save(id, Change(_order, SchemaImpact.Large));
        await _host.Send(new ConfirmAnalysisCommand(id, null));

        var again = await _host.Send(Analysis(id, [new(RequirementKind.Functional, "Only one requirement now.")],
            _product, [_product], [Change(_product, SchemaImpact.Small)]));

        Assert.True(again.IsSuccess, again.ToString());
        var analysis = await Analysis(id);
        Assert.Equal((WorkItemStatus.Analyzed, true), (analysis.Status, analysis.AwaitingConfirmation));
        Assert.Equal(["Only one requirement now."], analysis.Requirements.Select(r => r.Text));
        Assert.Equal(["Product"], analysis.TouchedClasses.Select(c => c.Name));
        Assert.Equal(SchemaImpact.Small, analysis.SchemaImpact);
        var change = Assert.Single(analysis.SchemaChanges); // the earlier one is discarded
        Assert.Equal(_product, change.ClassId);
    }

    [Fact]
    public async Task A_new_analysis_builds_on_pending_changes_of_other_features()
    {
        var first = await ClaimedFeature("Give customers a tier");
        await Save(first, Change(_customer, SchemaImpact.Small, "Add column Customer.Tier"));
        var second = await ClaimedFeature("Discount by customer tier");

        var pending = await _host.Query(new ListSchemaChangesQuery([_customer]));
        var builtOn = Assert.Single(pending);
        Assert.Equal((first, "Add column Customer.Tier"), (builtOn.WorkItemId, builtOn.Description));

        await _host.Send(Analysis(second, Requirements(), _order, [_order, _customer], [], [new DependencyInput(first, "uses Customer.Tier")]));
        var dependency = Assert.Single((await Analysis(second)).DependsOn);
        Assert.Equal((first, "Give customers a tier", "uses Customer.Tier"), (dependency.WorkItemId, dependency.Title, dependency.Reason));
    }

    [Fact]
    public async Task Invalid_analyses_are_refused()
    {
        var id = await ClaimedFeature("Apply a discount to an order");

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(Analysis(id, Requirements(), _product, [_order], []))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(Analysis(id, Requirements(), _order, [_order, Guid.CreateVersion7()], []))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(Analysis(id, [new(RequirementKind.NonFunctional, "Fast.")], _order, [_order], []))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(Analysis(id, Requirements(), _order, [_order], [], [new DependencyInput(id, null)]))).Error?.Kind);
    }

    [Fact]
    public async Task Only_developers_analyze_and_not_while_someone_else_holds_the_claim()
    {
        var id = await ClaimedFeature("Apply a discount to an order");

        _host.ActAs(_dev2);
        Assert.Equal(ErrorKind.Conflict, (await Save(id)).Error?.Kind);
        _host.ActAs(_author);
        Assert.Equal(ErrorKind.Denied, (await Save(id)).Error?.Kind);
    }

    [Fact]
    public async Task A_draft_cannot_be_analyzed()
    {
        _host.ActAs(_author);
        var draft = (await _host.Send(new CreateFeatureCommand("Print receipts", ""))).Value;
        _host.ActAs(_dev);

        Assert.Equal(ErrorKind.Conflict, (await Save(draft)).Error?.Kind);
    }

    [Fact]
    public async Task Schema_changes_are_marked_applied_only_when_confirmed_and_large_ones_by_a_dba()
    {
        var id = await ClaimedFeature("Apply a discount to an order");
        await Save(id, Change(_order, SchemaImpact.Small), Change(_customer, SchemaImpact.Large));
        var changes = (await Analysis(id)).SchemaChanges;
        var small = changes.Single(c => c.Impact == SchemaImpact.Small).Id;
        var large = changes.Single(c => c.Impact == SchemaImpact.Large).Id;

        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new MarkAppliedCommand(small))).Error?.Kind); // still pending
        await _host.Send(new ConfirmAnalysisCommand(id, null));

        Assert.True((await _host.Send(new MarkAppliedCommand(small))).IsSuccess);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new MarkAppliedCommand(large))).Error?.Kind);
        _host.ActAs(_dba);
        Assert.True((await _host.Send(new MarkAppliedCommand(large))).IsSuccess);

        var applied = await _host.Query(new ListSchemaChangesQuery(Statuses: [SchemaChangeStatus.Applied]));
        Assert.Equal(2, applied.Count);
    }

    [Fact]
    public async Task Comments_are_listed_oldest_first_with_their_authors()
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand("Print receipts", ""))).Value;
        await _host.Send(new AddCommentCommand(id, "First."));
        _host.Clock.Now = _host.Clock.Now.AddMinutes(1);
        _host.ActAs(_approver);
        await _host.Send(new AddCommentCommand(id, "Second."));

        var comments = (await _host.Query(new ListCommentsQuery(id))).Value;

        Assert.Equal([("Sam Author", "First."), ("Alex Approver", "Second.")], comments.Select(c => (c.Author!, c.Body)));
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new AddCommentCommand(id, " "))).Error?.Kind);
    }

    // ---- Helpers ----

    private Task<Guid> ClassId(string name) => _host.Db(db => db.ClassProfiles.Where(c => c.Name == name).Select(c => c.Id).SingleAsync(Ct));

    /// <summary>An accepted feature claimed by the first developer. Leaves the developer acting.</summary>
    private async Task<Guid> ClaimedFeature(string title)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SaveDraftCommand(id, $"# {title}"));
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        _host.ActAs(_dev);
        Assert.True((await _host.Send(new ClaimJobCommand(id))).IsSuccess);
        return id;
    }

    private static IReadOnlyList<RequirementInput> Requirements() =>
    [
        new(RequirementKind.Functional, "The cashier can apply a percentage discount to an order."),
        new(RequirementKind.NonFunctional, "The total updates within a second."),
    ];

    private static ProposedSchemaChange Change(Guid classId, SchemaImpact impact, string description = "Add a column") =>
        new(classId, description, impact);

    private Task<Result<AnalysisOutcome>> Save(Guid id, params ProposedSchemaChange[] changes) => Save(id, 0.1, changes);

    private Task<Result<AnalysisOutcome>> Save(Guid id, double likelihood, params ProposedSchemaChange[] changes) =>
        _host.Send(Analysis(id, Requirements(), _order,
            changes.Select(c => c.ClassId!.Value).Append(_order).Distinct().ToList(), changes, likelihood: likelihood));

    private static SaveAnalysisCommand Analysis(
        Guid id, IReadOnlyList<RequirementInput> requirements, Guid owner, IReadOnlyList<Guid> touched,
        IReadOnlyList<ProposedSchemaChange> changes, IReadOnlyList<DependencyInput>? dependsOn = null, double likelihood = 0.1) =>
        new(id, requirements, owner, touched, changes, dependsOn ?? [], Difficulty.Medium, likelihood, "Touches only Order; no dependents.");

    private async Task<AnalysisView> Analysis(Guid id) => (await _host.Query(new GetAnalysisQuery(id))).Value;
}
