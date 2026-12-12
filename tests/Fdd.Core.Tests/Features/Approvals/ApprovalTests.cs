using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Approvals.Commands.CloseAsRejected;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Commands.UpdateFeature;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using static Fdd.Core.Domain.WorkItems.ApprovalDecision;

namespace Fdd.Core.Tests.Features.Approvals;

/// <summary>Submit, decide, accept or reject, under the preset rules from the design doc.</summary>
public sealed class ApprovalTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CoreTestHost _host = null!;
    private Guid _owner, _author, _alex, _blair, _senior;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _alex = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _blair = await _host.AddPerson("Blair Approver", BuiltInRoles.Stakeholder);
        _senior = await _host.AddPerson("Chris Senior", BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper);
        await UsePreset(Presets.SmallTeam);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task The_named_approver_approves_and_the_feature_is_accepted()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Person(_alex));

        var result = await Decide(_alex, id, Approved);

        Assert.True(result.IsSuccess, result.ToString());
        Assert.Equal(WorkItemStatus.Accepted, await StatusOf(id));
    }

    [Fact]
    public async Task Anyone_holding_a_requested_role_can_approve()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Role(CoreTestHost.RoleId(BuiltInRoles.SeniorDeveloper)));

        Assert.True((await Decide(_senior, id, Approved)).IsSuccess);
        Assert.Equal(WorkItemStatus.Accepted, await StatusOf(id));
    }

    [Fact]
    public async Task Someone_who_is_not_a_required_approver_is_refused()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Person(_alex));

        var result = await Decide(_blair, id, Approved);

        Assert.Equal(ErrorKind.Denied, result.Error?.Kind);
        Assert.Equal(WorkItemStatus.WaitingForApproval, await StatusOf(id));
    }

    [Fact]
    public async Task Only_the_author_can_submit()
    {
        var id = await DraftFeature();
        _host.ActAs(_alex);

        var result = await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_blair)]));

        Assert.Equal(ErrorKind.Denied, result.Error?.Kind);
    }

    [Fact]
    public async Task An_approver_outside_the_project_is_refused()
    {
        var id = await DraftFeature();
        _host.ActAs(_author);

        var result = await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(Guid.CreateVersion7())]));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
        Assert.Equal(WorkItemStatus.Draft, await StatusOf(id));
    }

    [Fact]
    public async Task Submitting_writes_the_approval_requests_and_an_outbox_event()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Person(_alex), ApproverRef.Person(_blair));

        var requests = await _host.Db(db => db.WorkItemApprovals.Where(a => a.WorkItemId == id).ToListAsync(Ct));
        Assert.Equal(2, requests.Count);
        Assert.All(requests, r => Assert.Equal(Pending, r.Decision));
        Assert.True(await _host.Db(db => db.OutboxMessages.AnyAsync(m => m.Type == "FeatureSubmitted", Ct)));
    }

    [Fact]
    public async Task With_all_named_approvers_required_one_approval_is_not_enough()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Person(_alex), ApproverRef.Person(_blair));

        await Decide(_alex, id, Approved);
        Assert.Equal(WorkItemStatus.WaitingForApproval, await StatusOf(id));

        await Decide(_blair, id, Approved);
        Assert.Equal(WorkItemStatus.Accepted, await StatusOf(id));
    }

    [Fact]
    public async Task A_rejection_blocks_acceptance_until_the_reviewer_changes_their_vote()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Person(_alex), ApproverRef.Person(_blair));

        await Decide(_alex, id, Rejected, "Out of scope for this quarter.");
        await Decide(_blair, id, Approved);
        Assert.Equal(WorkItemStatus.WaitingForApproval, await StatusOf(id));
        var rejection = Assert.Single((await _host.Query(new GetWorkItemQuery(id))).Value.Rejections);
        Assert.Equal(("Alex Approver", "Out of scope for this quarter."), (rejection.By, rejection.Reason));

        await Decide(_alex, id, Approved);
        Assert.Equal(WorkItemStatus.Accepted, await StatusOf(id));
        var summary = (await _host.Query(new GetWorkItemQuery(id))).Value;
        Assert.Equal((2, 0, 0), (summary.ApprovalsApproved, summary.ApprovalsRejected, summary.ApprovalsPending));
    }

    [Fact]
    public async Task A_rejection_needs_a_reason()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Person(_alex));

        var result = await Decide(_alex, id, Rejected, reason: " ");

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
    }

    [Fact]
    public async Task The_author_cannot_name_themselves_as_an_approver()
    {
        var id = await DraftFeature();
        _host.ActAs(_author);

        var result = await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_author)]));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
    }

    [Fact]
    public async Task The_author_cannot_decide_on_their_own_feature_even_through_a_role()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Role(CoreTestHost.RoleId(BuiltInRoles.Stakeholder)));

        Assert.Equal(ErrorKind.Denied, (await Decide(_author, id, Approved)).Error?.Kind);
        Assert.Equal(WorkItemStatus.WaitingForApproval, await StatusOf(id));

        _host.ActAs(_alex);
        Assert.Contains((await _host.Query(new ListSessionStartQuery())).ApprovalsWaitingForYou, w => w.Id == id);
        _host.ActAs(_author);
        Assert.DoesNotContain((await _host.Query(new ListSessionStartQuery())).ApprovalsWaitingForYou, w => w.Id == id);

        await Decide(_alex, id, Approved);
        Assert.Equal(WorkItemStatus.Accepted, await StatusOf(id));
    }

    [Fact]
    public async Task In_solo_mode_a_submitted_feature_is_accepted_without_an_approval()
    {
        await UsePreset(Presets.Solo);
        var id = await DraftFeature();

        await Submit(id);

        Assert.Equal(WorkItemStatus.Accepted, await StatusOf(id));
        Assert.Empty(await _host.Db(db => db.WorkItemApprovals.Where(a => a.WorkItemId == id).ToListAsync(Ct)));

        // An update needs no approval either: the new version is accepted as it is.
        Assert.True((await _host.Send(new UpdateFeatureCommand(id, "# Calculate the total\n\nNow with tax."))).IsSuccess);
        Assert.Equal(WorkItemStatus.Accepted, await StatusOf(id));
    }

    [Fact]
    public async Task With_approvals_needed_a_feature_cannot_be_submitted_without_an_approver()
    {
        var id = await DraftFeature();
        _host.ActAs(_author);

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new SubmitFeatureCommand(id, []))).Error?.Kind);
    }

    [Fact]
    public async Task The_company_preset_needs_at_least_two_approvers()
    {
        await UsePreset(Presets.Company);
        var id = await DraftFeature();
        _host.ActAs(_author);

        var result = await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_alex)]));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
        Assert.Contains("2", result.Error!.Message);
    }

    [Fact]
    public async Task The_author_closes_a_rejected_feature_as_rejected()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Person(_alex));
        await Decide(_alex, id, Rejected, "Duplicates the refund feature.");
        _host.ActAs(_author);

        var result = await _host.Send(new CloseAsRejectedCommand(id, "Agreed, it duplicates the refund feature."));

        Assert.True(result.IsSuccess, result.ToString());
        Assert.Equal(WorkItemStatus.Rejected, await StatusOf(id));
    }

    [Fact]
    public async Task A_feature_cannot_be_closed_as_rejected_without_a_standing_rejection()
    {
        var id = await DraftFeature();
        await Submit(id, ApproverRef.Person(_alex));
        _host.ActAs(_owner);

        var result = await _host.Send(new CloseAsRejectedCommand(id, "Not needed."));

        Assert.Equal(ErrorKind.Conflict, result.Error?.Kind);
    }

    [Fact]
    public async Task Decisions_on_a_feature_not_waiting_for_approval_are_refused()
    {
        var id = await DraftFeature();

        var result = await Decide(_alex, id, Approved);

        Assert.Equal(ErrorKind.Conflict, result.Error?.Kind);
    }

    private async Task<Guid> DraftFeature()
    {
        _host.ActAs(_author);
        var created = await _host.Send(new CreateFeatureCommand("Calculate the total of a sale", "Use case"));
        Assert.True(created.IsSuccess, created.ToString());
        return created.Value;
    }

    private async Task Submit(Guid id, params ApproverRef[] approvers)
    {
        _host.ActAs(_author);
        var result = await _host.Send(new SubmitFeatureCommand(id, approvers));
        Assert.True(result.IsSuccess, result.ToString());
    }

    private Task<Result> Decide(Guid person, Guid id, ApprovalDecision decision, string? reason = null)
    {
        _host.ActAs(person);
        return _host.Send(new RecordDecisionCommand(id, decision, reason));
    }

    private async Task<WorkItemStatus> StatusOf(Guid id) => (await _host.Query(new GetWorkItemQuery(id))).Value.Status;

    private async Task UsePreset(string preset)
    {
        _host.ActAs(_owner);
        Assert.True((await _host.Send(new ApplyPresetCommand(preset))).IsSuccess);
    }

    private async Task ChangeSetting(string key, string value)
    {
        _host.ActAs(_owner);
        Assert.True((await _host.Send(new ChangeSettingCommand(key, value))).IsSuccess);
    }
}
