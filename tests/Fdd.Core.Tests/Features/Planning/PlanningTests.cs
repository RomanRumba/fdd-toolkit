using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Planning.Commands.SetPriorities;
using Fdd.Core.Features.Planning.Queries.ListTodo;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Features.Planning;

public sealed class PlanningTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CoreTestHost _host = null!;
    private Guid _owner, _author, _approver, _dev, _order;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam));
        _host.ActAs(_dev);
        _order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Analyzed_features_are_listed_with_their_estimate_and_ordered_by_priority()
    {
        var a = await AnalyzedFeature("Apply a discount to an order", Difficulty.Hard);
        var b = await AnalyzedFeature("Print receipts", Difficulty.Low);

        _host.ActAs(_author);
        var set = await _host.Send(new SetPrioritiesCommand([new(b, 1), new(a, 2)]));

        Assert.True(set.IsSuccess, set.ToString());
        var plan = await _host.Query(new ListTodoQuery());
        Assert.Equal([b, a], plan.Ready.Select(i => i.Id));
        var first = plan.Ready[0];
        Assert.Equal((1, Difficulty.Low, "Order"), (first.Priority, first.Difficulty, first.Owner));
        Assert.Equal(2, await _host.Db(db => db.OutboxMessages.CountAsync(m => m.Type == "PriorityChanged", Ct)));
    }

    [Fact]
    public async Task Unprioritized_features_come_last()
    {
        var a = await AnalyzedFeature("Apply a discount to an order");
        var b = await AnalyzedFeature("Print receipts");
        _host.ActAs(_author);
        await _host.Send(new SetPrioritiesCommand([new(b, 1)]));

        Assert.Equal([b, a], (await _host.Query(new ListTodoQuery())).Ready.Select(i => i.Id));
    }

    [Fact]
    public async Task Priorities_are_saved_all_together_or_not_at_all()
    {
        var ready = await AnalyzedFeature("Apply a discount to an order");
        var notReady = await AcceptedFeature("Print receipts");

        _host.ActAs(_author);
        var result = await _host.Send(new SetPrioritiesCommand([new(ready, 1), new(notReady, 2)]));

        Assert.Equal(ErrorKind.Conflict, result.Error?.Kind);
        Assert.Null((await _host.Query(new ListTodoQuery())).Ready.Single().Priority);
        Assert.Equal(0, await _host.Db(db => db.OutboxMessages.CountAsync(m => m.Type == "PriorityChanged", Ct)));
    }

    [Fact]
    public async Task Bad_priority_input_is_refused()
    {
        var id = await AnalyzedFeature("Apply a discount to an order");
        _host.ActAs(_author);

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SetPrioritiesCommand([new(id, 0)]))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SetPrioritiesCommand([new(id, 1), new(id, 2)]))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SetPrioritiesCommand([]))).Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await _host.Send(new SetPrioritiesCommand([new(Guid.CreateVersion7(), 1)]))).Error?.Kind);
    }

    [Fact]
    public async Task Developers_do_not_prioritize()
    {
        var id = await AnalyzedFeature("Apply a discount to an order");
        _host.ActAs(_dev);

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new SetPrioritiesCommand([new(id, 1)]))).Error?.Kind);
    }

    [Fact]
    public async Task Features_not_ready_are_reported_separately()
    {
        await AnalyzedFeature("Apply a discount to an order");
        await AcceptedFeature("Print receipts");
        var unconfirmed = await AcceptedFeature("Send a reminder");
        await Analyze(unconfirmed);

        var plan = await _host.Query(new ListTodoQuery());

        Assert.Single(plan.Ready);
        Assert.Equal([unconfirmed], plan.AwaitingConfirmation.Select(w => w.Id));
        Assert.Equal(1, plan.NotAnalyzedYet);
    }

    [Fact]
    public async Task Dependencies_are_shown_with_their_priority()
    {
        var tier = await AnalyzedFeature("Give customers a tier");
        var discount = await AcceptedFeature("Discount by customer tier");
        await Analyze(discount, dependsOn: [new DependencyInput(tier, "uses Customer.Tier")]);
        await _host.Send(new ConfirmAnalysisCommand(discount, null));
        _host.ActAs(_author);
        await _host.Send(new SetPrioritiesCommand([new(tier, 2)]));

        var item = (await _host.Query(new ListTodoQuery())).Ready.Single(i => i.Id == discount);

        var dependency = Assert.Single(item.DependsOn);
        Assert.Equal((tier, "Give customers a tier", 2), (dependency.WorkItemId, dependency.Title, dependency.Priority));
    }

    [Fact]
    public async Task Confirmed_core_features_are_planned_directly()
    {
        await AnalyzedFeature("Change how totals are stored", likelihood: 0.9);

        var item = Assert.Single((await _host.Query(new ListTodoQuery())).Ready);
        Assert.True(item.TouchesCoreSystem);
    }

    // ---- Helpers ----

    private async Task<Guid> AcceptedFeature(string title)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        return id;
    }

    private async Task<Guid> AnalyzedFeature(string title, Difficulty difficulty = Difficulty.Medium, double likelihood = 0.1)
    {
        var id = await AcceptedFeature(title);
        await Analyze(id, difficulty, likelihood);
        var confirmed = await _host.Send(new ConfirmAnalysisCommand(id, null));
        Assert.True(confirmed.IsSuccess, confirmed.ToString());
        return id;
    }

    private async Task Analyze(Guid id, Difficulty difficulty = Difficulty.Medium, double likelihood = 0.1, IReadOnlyList<DependencyInput>? dependsOn = null)
    {
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        var saved = await _host.Send(new SaveAnalysisCommand(id,
            [new RequirementInput(RequirementKind.Functional, "Does the thing.")],
            _order, [_order], [], dependsOn ?? [], difficulty, likelihood, "Reasons."));
        Assert.True(saved.IsSuccess, saved.ToString());
    }
}
