using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Documents.Queries.GetDocumentVersion;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.CancelWorkItem;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;
using Fdd.Core.Features.WorkItems.Commands.ReleaseJob;
using Fdd.Core.Features.WorkItems.Commands.RequestClarification;
using Fdd.Core.Features.WorkItems.Commands.ResolveClarification;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Commands.UpdateFeature;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Features.WorkItems;

/// <summary>From an accepted feature to analysis: the queue, the feature file, clarification, update and cancel.</summary>
public sealed class AcceptedToAnalysisTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private CoreTestHost _host = null!;
    private Guid _owner, _author, _approver, _dev, _dev2;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _dev2 = await _host.AddPerson("Eli Developer", BuiltInRoles.Developer);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    // ---- Queue ----

    [Fact]
    public async Task A_developer_claims_an_accepted_feature_and_gets_the_file_to_write()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");

        _host.ActAs(_dev);
        var claim = await _host.Send(new ClaimJobCommand(id));

        Assert.True(claim.IsSuccess, claim.ToString());
        Assert.Equal("analyze", claim.Value.Job);
        Assert.StartsWith("docs/features/todo/calculate-the-total-of-a-sale-", claim.Value.FeatureFilePath);
        Assert.EndsWith(".md", claim.Value.FeatureFilePath);
        Assert.False(claim.Value.FileAlreadyRecorded);
        Assert.Contains("Use case v1", claim.Value.DocumentContent);
        Assert.Equal(_host.Clock.Now.UtcDateTime.AddHours(4), claim.Value.ClaimExpiresAt);
    }

    [Fact]
    public async Task A_claim_for_another_job_than_the_waiting_one_is_refused_and_changes_nothing()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_dev);

        var wrong = await _host.Send(new ClaimJobCommand(id, Job: "review"));

        Assert.Equal(ErrorKind.Conflict, wrong.Error?.Kind);
        Assert.Contains("The waiting job is 'analyze', not 'review'", wrong.Error!.Message);
        Assert.Null(await _host.Db(db => db.WorkItems.Where(w => w.Id == id).Select(w => w.ClaimedById).SingleAsync(Ct)));
        Assert.True((await _host.Send(new ClaimJobCommand(id, Job: "Analyze"))).IsSuccess);
    }

    [Fact]
    public async Task Once_the_feature_file_is_recorded_a_claim_does_not_send_the_write_up_again()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_dev);
        var first = (await _host.Send(new ClaimJobCommand(id))).Value;
        await _host.Send(new RecordFeatureFileCommand(id, first.FeatureFilePath!));

        var again = (await _host.Send(new ClaimJobCommand(id))).Value;

        Assert.True(again.FileAlreadyRecorded);
        Assert.Null(again.DocumentContent);
        Assert.NotNull(again.DocumentVersion);
    }

    [Fact]
    public async Task Two_developers_cannot_hold_the_same_job_until_the_claim_expires()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));

        _host.ActAs(_dev2);
        var second = await _host.Send(new ClaimJobCommand(id));
        Assert.Equal(ErrorKind.Conflict, second.Error?.Kind);

        _host.Clock.Now = _host.Clock.Now.AddHours(5);
        Assert.True((await _host.Send(new ClaimJobCommand(id))).IsSuccess);
    }

    [Fact]
    public async Task Claiming_again_renews_your_own_claim()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        _host.Clock.Now = _host.Clock.Now.AddHours(3);

        var renewed = await _host.Send(new ClaimJobCommand(id));

        Assert.Equal(_host.Clock.Now.UtcDateTime.AddHours(4), renewed.Value.ClaimExpiresAt);
    }

    [Fact]
    public async Task Only_developers_claim_and_only_queued_work()
    {
        var accepted = await AcceptedFeature("Calculate the total of a sale");
        var draft = await Draft("Print receipts");

        _host.ActAs(_author);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ClaimJobCommand(accepted))).Error?.Kind);
        _host.ActAs(_dev);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new ClaimJobCommand(draft))).Error?.Kind);
    }

    [Fact]
    public async Task Only_the_claimant_or_a_project_owner_releases_a_claim()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));

        _host.ActAs(_dev2);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ReleaseJobCommand(id))).Error?.Kind);
        _host.ActAs(_owner);
        Assert.True((await _host.Send(new ReleaseJobCommand(id))).IsSuccess);
        Assert.Null((await Summary(id)).ClaimedById);
    }

    [Theory]
    [InlineData("src/feature.md")]
    [InlineData("docs/features/todo/../../secret.md")]
    [InlineData("docs/features/todo/feature.txt")]
    [InlineData("")]
    public async Task Feature_file_paths_outside_docs_features_are_refused(string path)
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_dev);

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RecordFeatureFileCommand(id, path))).Error?.Kind);
    }

    [Fact]
    public async Task The_feature_file_path_is_recorded_and_returned_on_the_next_claim()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));

        Assert.True((await _host.Send(new RecordFeatureFileCommand(id, @"docs\features\todo\total.md"))).IsSuccess);

        Assert.Equal("docs/features/todo/total.md", (await Summary(id)).FeatureFilePath);
        var again = await _host.Send(new ClaimJobCommand(id));
        Assert.Equal(("docs/features/todo/total.md", true), (again.Value.FeatureFilePath, again.Value.FileAlreadyRecorded));
    }

    [Fact]
    public async Task Another_developer_cannot_record_a_file_for_a_claimed_feature()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));

        _host.ActAs(_dev2);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new RecordFeatureFileCommand(id, "docs/features/todo/x.md"))).Error?.Kind);
    }

    // ---- Clarification ----

    [Fact]
    public async Task Sending_back_for_clarification_saves_the_file_and_takes_it_out_of_the_repo()
    {
        var id = await PickedUp("Calculate the total of a sale", "docs/features/todo/total.md");

        var sent = await _host.Send(new RequestClarificationCommand(id, "Are taxes included in the total?", "Use case v1 + notes"));

        Assert.True(sent.IsSuccess, sent.ToString());
        Assert.Equal("docs/features/todo/total.md", sent.Value.Path);
        var summary = await Summary(id);
        Assert.Equal(WorkItemStatus.NeedsClarification, summary.Status);
        Assert.Null(summary.FeatureFilePath);
        Assert.Null(summary.ClaimedById);
        Assert.Equal(2, (await _host.Query(new GetDocumentVersionQuery(id))).Value.LatestVersion);

        _host.ActAs(_author);
        var start = await _host.Query(new ListSessionStartQuery());
        var waiting = Assert.Single(start.NeedsYourClarification);
        Assert.Equal("Are taxes included in the total?", waiting.Note);
    }

    [Fact]
    public async Task A_minor_clarification_goes_straight_back_to_analysis()
    {
        var id = await PickedUp("Calculate the total of a sale", "docs/features/todo/total.md");
        await _host.Send(new RequestClarificationCommand(id, "Taxes?", null));

        _host.ActAs(_author);
        var resolved = await _host.Send(new ResolveClarificationCommand(id, "Use case v1, taxes included.", MaterialChange: false));

        Assert.True(resolved.IsSuccess, resolved.ToString());
        var summary = await Summary(id);
        Assert.Equal(WorkItemStatus.Accepted, summary.Status);
        Assert.Equal(1, summary.ApprovalRound);
    }

    [Fact]
    public async Task A_material_clarification_asks_the_same_approvers_again()
    {
        var id = await PickedUp("Calculate the total of a sale", "docs/features/todo/total.md");
        await _host.Send(new RequestClarificationCommand(id, "Taxes?", null));

        _host.ActAs(_author);
        await _host.Send(new ResolveClarificationCommand(id, "A different use case.", MaterialChange: true));

        var summary = await Summary(id);
        Assert.Equal(WorkItemStatus.WaitingForApproval, summary.Status);
        Assert.Equal((2, 1, 0), (summary.ApprovalRound, summary.ApprovalsPending, summary.ApprovalsApproved));
        _host.ActAs(_approver);
        Assert.Contains((await _host.Query(new ListSessionStartQuery())).ApprovalsWaitingForYou, w => w.Id == id);
    }

    [Fact]
    public async Task The_approved_version_is_marked_for_comparison()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");

        var document = (await _host.Query(new GetDocumentVersionQuery(id))).Value;

        Assert.Equal(1, document.ApprovedVersion);
        Assert.True(document.IsApprovedVersion);
    }

    [Fact]
    public async Task Only_developers_send_a_feature_back()
    {
        var id = await AcceptedFeature("Calculate the total of a sale");
        _host.ActAs(_author);

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new RequestClarificationCommand(id, "?", null))).Error?.Kind);
    }

    // ---- Update ----

    [Fact]
    public async Task Updating_an_accepted_feature_resets_approvals_and_takes_the_file_out()
    {
        var id = await PickedUp("Calculate the total of a sale", "docs/features/todo/total.md");

        _host.ActAs(_approver); // any stakeholder may update
        var updated = await _host.Send(new UpdateFeatureCommand(id, "Use case v2"));

        Assert.True(updated.IsSuccess, updated.ToString());
        Assert.Equal("docs/features/todo/total.md", updated.Value.Path);
        var summary = await Summary(id);
        Assert.Equal(WorkItemStatus.WaitingForApproval, summary.Status);
        Assert.Equal((2, 1), (summary.ApprovalRound, summary.ApprovalsPending));
        Assert.Null(summary.FeatureFilePath);
        Assert.Null(summary.ClaimedById);
    }

    [Fact]
    public async Task Updating_while_waiting_for_approval_starts_a_new_round()
    {
        var id = await Draft("Calculate the total of a sale");
        await Submit(id);
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Rejected, "Missing refunds."));

        _host.ActAs(_author);
        await _host.Send(new UpdateFeatureCommand(id, "Use case v2 with refunds"));

        var summary = await Summary(id);
        Assert.Equal((WorkItemStatus.WaitingForApproval, 2, 0, 1), (summary.Status, summary.ApprovalRound, summary.ApprovalsRejected, summary.ApprovalsPending));
    }

    [Fact]
    public async Task A_draft_is_saved_not_updated_and_developers_cannot_update()
    {
        var draft = await Draft("Print receipts");
        var accepted = await AcceptedFeature("Calculate the total of a sale");

        _host.ActAs(_author);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new UpdateFeatureCommand(draft, "x"))).Error?.Kind);
        _host.ActAs(_dev);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new UpdateFeatureCommand(accepted, "x"))).Error?.Kind);
    }

    // ---- Cancel ----

    [Fact]
    public async Task Cancelling_discards_unapplied_schema_changes_and_returns_the_file()
    {
        var id = await PickedUp("Calculate the total of a sale", "docs/features/todo/total.md");
        await _host.Db(async db =>
        {
            db.SchemaChanges.Add(new SchemaChange(_host.ProjectId, id, null, "Add TaxRate column", SchemaImpact.Small));
            await db.SaveChangesAsync(Ct);
        });

        _host.ActAs(_author);
        var cancelled = await _host.Send(new CancelWorkItemCommand(id, "No longer needed."));

        Assert.True(cancelled.IsSuccess, cancelled.ToString());
        Assert.Equal("docs/features/todo/total.md", cancelled.Value.Path);
        Assert.Equal(WorkItemStatus.Cancelled, (await Summary(id)).Status);
        Assert.Equal(SchemaChangeStatus.Discarded, await _host.Db(db => db.SchemaChanges.Select(s => s.Status).SingleAsync(Ct)));
    }

    [Fact]
    public async Task Only_the_author_or_a_project_owner_cancels()
    {
        var id = await Draft("Print receipts");

        _host.ActAs(_approver);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new CancelWorkItemCommand(id, "Mine now."))).Error?.Kind);
        _host.ActAs(_owner);
        Assert.True((await _host.Send(new CancelWorkItemCommand(id, "Out of scope."))).IsSuccess);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new CancelWorkItemCommand(id, "Again."))).Error?.Kind);
    }

    // ---- Session start ----

    [Fact]
    public async Task The_session_start_check_shows_each_person_what_waits_for_them()
    {
        var draft = await Draft("Print receipts");
        var waiting = await Draft("Calculate the total of a sale");
        await Submit(waiting);
        var accepted = await AcceptedFeature("Send a reminder to a customer");

        _host.ActAs(_author);
        var author = await _host.Query(new ListSessionStartQuery());
        Assert.Equal("Sam Author", author.You);
        Assert.Contains(author.YourDrafts, w => w.Id == draft);
        Assert.Empty(author.WaitingForAnalysis); // not a developer

        _host.ActAs(_approver);
        var approver = await _host.Query(new ListSessionStartQuery());
        Assert.Equal([waiting], approver.ApprovalsWaitingForYou.Select(w => w.Id));

        _host.ActAs(_dev);
        Assert.Equal([accepted], (await _host.Query(new ListSessionStartQuery())).WaitingForAnalysis.Select(w => w.Id));
        await _host.Send(new ClaimJobCommand(accepted));
        var dev = await _host.Query(new ListSessionStartQuery());
        Assert.Empty(dev.WaitingForAnalysis);
        Assert.Equal([accepted], dev.YourClaims.Select(w => w.Id));

        _host.ActAs(_dev2);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).WaitingForAnalysis);
    }

    [Fact]
    public async Task An_approved_feature_is_analyzed_automatically_by_a_human_developer()
    {
        var id = await AcceptedFeature("Send a reminder to a customer");

        _host.ActAs(_approver); // not a developer
        Assert.Null((await Summary(id)).AnalyzeNow);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).AnalyzeNow!);
        _host.ActAs(await _host.AddAgent("Build Agent", BuiltInRoles.Developer)); // works from the queue
        Assert.Null((await Summary(id)).AnalyzeNow);

        _host.ActAs(_dev);
        Assert.True((await Summary(id)).AnalyzeNow);
        Assert.Equal([id], (await _host.Query(new ListSessionStartQuery())).AnalyzeNow!);

        await _host.Send(new ClaimJobCommand(id)); // it runs already
        Assert.Null((await Summary(id)).AnalyzeNow);
        _host.ActAs(_dev2);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).AnalyzeNow!);
    }

    [Fact]
    public async Task Automatic_analysis_can_be_turned_off_and_takes_at_most_three_features()
    {
        for (var i = 1; i <= 4; i++)
            await AcceptedFeature($"Print report {i} for a customer");

        _host.ActAs(_dev);
        var start = await _host.Query(new ListSessionStartQuery());
        Assert.Equal((4, 3), (start.WaitingForAnalysis.Count, start.AnalyzeNow!.Count));

        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.AnalyzeAutomatically, "false"));
        _host.ActAs(_dev);
        start = await _host.Query(new ListSessionStartQuery());
        Assert.Equal((4, 0), (start.WaitingForAnalysis.Count, start.AnalyzeNow!.Count)); // /analyze still works
    }

    [Fact]
    public async Task An_automatic_analysis_that_stopped_starts_again_only_when_the_write_up_changed()
    {
        var id = await AcceptedFeature("Send a reminder to a customer");
        _host.ActAs(_dev);
        await _host.Send(new AddCommentCommand(id, "Automatic analysis stopped: step 2 does not say who gets the reminder."));

        Assert.Null((await Summary(id)).AnalyzeNow);
        Assert.Equal([id], (await _host.Query(new ListSessionStartQuery())).WaitingForAnalysis.Select(w => w.Id));

        await _host.Send(new ClaimJobCommand(id));
        Assert.True((await _host.Send(new RequestClarificationCommand(id, "Who gets the reminder?", null))).IsSuccess);
        _host.Clock.Now = _host.Clock.Now.AddMinutes(1);
        _host.ActAs(_author);
        Assert.True((await _host.Send(new ResolveClarificationCommand(id, "# Send a reminder\n\nThe customer gets it.", false))).IsSuccess);

        _host.ActAs(_dev);
        Assert.True((await Summary(id)).AnalyzeNow);
    }

    [Fact]
    public async Task An_answered_approval_leaves_the_approvers_list()
    {
        var id = await Draft("Calculate the total of a sale");
        await Submit(id, ApproverRef.Person(_approver), ApproverRef.Person(_owner));

        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));

        Assert.Empty((await _host.Query(new ListSessionStartQuery())).ApprovalsWaitingForYou);
    }

    // ---- Helpers ----

    private async Task<Guid> Draft(string title)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SaveDraftCommand(id, $"# {title}\n\nUse case v1"));
        return id;
    }

    private async Task Submit(Guid id, params ApproverRef[] approvers)
    {
        _host.ActAs(_author);
        var submitted = await _host.Send(new SubmitFeatureCommand(id, approvers.Length > 0 ? approvers : [ApproverRef.Person(_approver)]));
        Assert.True(submitted.IsSuccess, submitted.ToString());
    }

    private async Task<Guid> AcceptedFeature(string title)
    {
        var id = await Draft(title);
        await Submit(id);
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        Assert.Equal(WorkItemStatus.Accepted, (await Summary(id)).Status);
        return id;
    }

    /// <summary>Accepted, claimed by the first developer, with its file recorded. Leaves the developer acting.</summary>
    private async Task<Guid> PickedUp(string title, string path)
    {
        var id = await AcceptedFeature(title);
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new RecordFeatureFileCommand(id, path));
        return id;
    }

    private async Task<WorkItemSummary> Summary(Guid id) => (await _host.Query(new GetWorkItemQuery(id))).Value;
}
