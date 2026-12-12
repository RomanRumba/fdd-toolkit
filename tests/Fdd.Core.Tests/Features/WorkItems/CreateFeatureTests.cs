using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Features.WorkItems;

public sealed class CreateFeatureTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stakeholder_creates_a_draft_feature()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Sam Stakeholder", BuiltInRoles.Stakeholder));

        var created = await host.Send(new CreateFeatureCommand("Calculate the total of a sale", "Short description"));

        Assert.True(created.IsSuccess, created.ToString());
        var summary = (await host.Query(new GetWorkItemQuery(created.Value))).Value;
        Assert.Equal(WorkItemStatus.Draft, summary.Status);
        Assert.Equal(WorkItemType.Feature, summary.Type);
        Assert.Equal(host.User.PersonId, summary.AuthorId);
        Assert.Contains(WorkItemStatus.WaitingForApproval, summary.AllowedNextStatuses);
    }

    [Fact]
    public async Task Creating_a_feature_writes_its_event_to_the_outbox_in_the_same_save()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Sam Stakeholder", BuiltInRoles.Stakeholder));

        await host.Send(new CreateFeatureCommand("Calculate the total of a sale", ""));

        var message = await host.Db(db => db.OutboxMessages.SingleAsync(Ct));
        Assert.Equal("StatusChanged", message.Type);
        Assert.Contains("\"to\":\"Draft\"", message.Payload);
        Assert.Equal(host.ProjectId, message.ProjectId);
    }

    [Fact]
    public async Task A_developer_who_is_not_a_stakeholder_is_refused()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Dana Developer", BuiltInRoles.Developer));

        var result = await host.Send(new CreateFeatureCommand("Calculate the total of a sale", ""));

        Assert.Equal(ErrorKind.Denied, result.Error?.Kind);
        Assert.Equal(0, await host.Db(db => db.WorkItems.CountAsync(Ct)));
    }

    [Fact]
    public async Task A_senior_developer_derives_a_feature_from_the_model_as_a_draft_for_approval()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Chris Senior", BuiltInRoles.SeniorDeveloper));

        var created = await host.Send(new CreateFeatureCommand("Calculate the total of a sale", "From the overall model."));

        Assert.True(created.IsSuccess, created.ToString());
        Assert.Equal(WorkItemStatus.Draft, (await host.Query(new GetWorkItemQuery(created.Value))).Value.Status);
    }

    [Fact]
    public async Task A_derived_draft_is_handed_to_a_stakeholder_who_then_completes_and_submits_it()
    {
        await using var host = await CoreTestHost.Start();
        var senior = await host.AddPerson("Chris Senior", BuiltInRoles.SeniorDeveloper);
        var stakeholder = await host.AddPerson("Sam Stakeholder", BuiltInRoles.Stakeholder);
        var approver = await host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        var developer = await host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        host.ActAs(senior);
        var id = (await host.Send(new CreateFeatureCommand("Calculate the total of a sale", "From the model."))).Value;
        await host.Send(new Fdd.Core.Features.WorkItems.Commands.SaveDraft.SaveDraftCommand(id, "# Calculate the total of a sale"));

        // Before the hand-over the stakeholder cannot touch it; a plain developer cannot be its author.
        host.ActAs(stakeholder);
        Assert.Equal(ErrorKind.Denied, (await host.Send(new Fdd.Core.Features.WorkItems.Commands.SaveDraft.SaveDraftCommand(id, "# Mine"))).Error!.Kind);
        Assert.Equal(ErrorKind.Denied, (await host.Send(new Fdd.Core.Features.WorkItems.Commands.HandOverDraft.HandOverDraftCommand(id, stakeholder))).Error!.Kind);
        host.ActAs(senior);
        Assert.Equal(ErrorKind.Invalid, (await host.Send(new Fdd.Core.Features.WorkItems.Commands.HandOverDraft.HandOverDraftCommand(id, developer))).Error!.Kind);

        Assert.True((await host.Send(new Fdd.Core.Features.WorkItems.Commands.HandOverDraft.HandOverDraftCommand(id, stakeholder))).IsSuccess);

        host.ActAs(stakeholder);
        Assert.True((await host.Send(new Fdd.Core.Features.WorkItems.Commands.SaveDraft.SaveDraftCommand(id, "# Calculate the total of a sale\n\n## Use case\n1. ..."))).IsSuccess);
        Assert.True((await host.Send(new Fdd.Core.Features.WorkItems.Commands.SubmitFeature.SubmitFeatureCommand(id, [ApproverRef.Person(approver)]))).IsSuccess);
        var summary = (await host.Query(new GetWorkItemQuery(id))).Value;
        Assert.Equal((stakeholder, WorkItemStatus.WaitingForApproval), (summary.AuthorId, summary.Status));

        // Once submitted it is no longer a draft, so it is not handed over again.
        host.ActAs(senior);
        Assert.Equal(ErrorKind.Conflict, (await host.Send(new Fdd.Core.Features.WorkItems.Commands.HandOverDraft.HandOverDraftCommand(id, senior))).Error!.Kind);
    }

    [Fact]
    public async Task A_blank_title_is_refused_and_nothing_is_saved()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Sam Stakeholder", BuiltInRoles.Stakeholder));

        var result = await host.Send(new CreateFeatureCommand("   ", ""));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
        Assert.Equal(0, await host.Db(db => db.WorkItems.CountAsync(Ct)));
        Assert.Equal(0, await host.Db(db => db.OutboxMessages.CountAsync(Ct)));
    }

    [Fact]
    public async Task A_work_item_in_another_project_is_not_found()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Sam Stakeholder", BuiltInRoles.Stakeholder));
        var id = (await host.Send(new CreateFeatureCommand("Calculate the total of a sale", ""))).Value;

        host.User.ProjectId = Guid.CreateVersion7();
        var result = await host.Query(new GetWorkItemQuery(id));

        Assert.Equal(ErrorKind.NotFound, result.Error?.Kind);
    }
}
