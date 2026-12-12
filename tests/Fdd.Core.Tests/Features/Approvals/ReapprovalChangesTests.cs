using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Documents;
using Fdd.Core.Features.Documents.Queries.GetDocumentVersion;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Commands.UpdateFeature;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;
using static Fdd.Core.Domain.WorkItems.ApprovalDecision;

namespace Fdd.Core.Tests.Features.Approvals;

/// <summary>An approver who sees a feature a second time is shown what changed, not only the whole write-up.</summary>
public sealed class ReapprovalChangesTests : IAsyncLifetime
{
    private const string First =
        "# Calculate the total of a sale\n\n## Use case\n1. The cashier scans the items.\n2. The system adds the prices.\n3. The system shows the total.\n";

    private const string Second =
        "# Calculate the total of a sale\n\n## Use case\n1. The cashier scans the items.\n2. The system adds the prices and the tax.\n3. The system shows the total.\n4. The cashier can print the total.\n";

    private CoreTestHost _host = null!;
    private Guid _owner, _author, _alex;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _alex = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _host.ActAs(_owner);
        Assert.True((await _host.Send(new ApplyPresetCommand(Presets.SmallTeam))).IsSuccess);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private async Task<Guid> SubmittedFeature()
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand("Calculate the total of a sale", "Use case"))).Value;
        Assert.True((await _host.Send(new SaveDraftCommand(id, First))).IsSuccess);
        Assert.True((await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_alex)]))).IsSuccess);
        return id;
    }

    private async Task Decide(Guid id, ApprovalDecision decision, string? reason = null)
    {
        _host.ActAs(_alex);
        Assert.True((await _host.Send(new RecordDecisionCommand(id, decision, reason))).IsSuccess);
    }

    private async Task Update(Guid id, string content)
    {
        _host.ActAs(_author);
        var updated = await _host.Send(new UpdateFeatureCommand(id, content));
        Assert.True(updated.IsSuccess, updated.ToString());
    }

    [Fact]
    public async Task A_first_approval_shows_no_changes()
    {
        var id = await SubmittedFeature();

        _host.ActAs(_alex);
        Assert.Null((await _host.Query(new GetDocumentVersionQuery(id))).Value.ChangesForApproval);
        var request = Assert.Single((await _host.Query(new ListSessionStartQuery())).ApprovalsWaitingForYou, w => w.Id == id);
        Assert.Null(request.Note);
    }

    [Fact]
    public async Task After_an_update_the_approver_sees_the_changes_since_the_approved_version()
    {
        var id = await SubmittedFeature();
        await Decide(id, Approved);
        await Update(id, Second);

        _host.ActAs(_alex);
        var document = (await _host.Query(new GetDocumentVersionQuery(id))).Value;
        var changes = Assert.IsType<DocumentChanges>(document.ChangesForApproval);
        Assert.Equal(("approved", 1, 2), (changes.Since, changes.SinceVersion, changes.Version));
        Assert.Equal((2, 1), (changes.LinesAdded, changes.LinesRemoved));
        Assert.Contains("-2. The system adds the prices.\n", changes.Diff);
        Assert.Contains("+2. The system adds the prices and the tax.\n", changes.Diff);
        Assert.Contains("+4. The cashier can print the total.\n", changes.Diff);
        Assert.DoesNotContain("# Calculate", changes.Diff); // only a little context around the changes
        Assert.StartsWith("@@ line 3 @@\n", changes.Diff);

        var request = Assert.Single((await _host.Query(new ListSessionStartQuery())).ApprovalsWaitingForYou, w => w.Id == id);
        Assert.Equal("changed since the approved version 1: +2 / -1 lines", request.Note);

        var summary = (await _host.Query(new GetWorkItemQuery(id))).Value;
        Assert.Equal((2, 1), (summary.LatestVersion, summary.ApprovedVersion));

        // An older version read on purpose carries no changes.
        Assert.Null((await _host.Query(new GetDocumentVersionQuery(id, 1))).Value.ChangesForApproval);
    }

    [Fact]
    public async Task After_a_rejection_the_changes_are_since_the_rejected_version()
    {
        var id = await SubmittedFeature();
        await Decide(id, Rejected, "Say how tax is added.");
        await Update(id, Second);

        _host.ActAs(_alex);
        var changes = (await _host.Query(new GetDocumentVersionQuery(id))).Value.ChangesForApproval;
        Assert.NotNull(changes);
        Assert.Equal(("previous", 1), (changes.Since, changes.SinceVersion));
        var summary = (await _host.Query(new GetWorkItemQuery(id))).Value;
        Assert.Null(summary.ApprovedVersion);
        Assert.Empty(summary.Rejections); // a new round
        var earlier = Assert.Single(summary.PreviousRoundRejections!);
        Assert.Equal(("Alex Approver", "Say how tax is added."), (earlier.By, earlier.Reason));
    }

    [Fact]
    public async Task Once_approved_again_no_changes_are_shown()
    {
        var id = await SubmittedFeature();
        await Decide(id, Approved);
        await Update(id, Second);
        await Decide(id, Approved);

        _host.ActAs(_alex);
        Assert.Null((await _host.Query(new GetDocumentVersionQuery(id))).Value.ChangesForApproval);
        Assert.Equal(2, (await _host.Query(new GetWorkItemQuery(id))).Value.ApprovedVersion);
    }

    [Fact]
    public void The_diff_marks_added_and_removed_lines_with_context()
    {
        var changes = TextDiff.Compare(1, "approved", "a\nb\nc\nd\ne\nf\ng\nh\nj\nk", 2, "a\nb\nc\nX\ne\nf\ng\nh\nj\nk\ni");

        Assert.Equal((2, 1), (changes.LinesAdded, changes.LinesRemoved));
        Assert.Equal("@@ line 2 @@\n b\n c\n-d\n+X\n e\n f\n@@ line 9 @@\n j\n k\n+i\n", changes.Diff);
        Assert.False(changes.Truncated);
    }

    [Fact]
    public void A_long_diff_is_cut_and_says_so()
    {
        var old = string.Join("\n", Enumerable.Range(0, 400).Select(i => $"old {i}"));
        var current = string.Join("\n", Enumerable.Range(0, 400).Select(i => $"new {i}"));

        var changes = TextDiff.Compare(1, "approved", old, 2, current);

        Assert.True(changes.Truncated);
        Assert.Equal((400, 400), (changes.LinesAdded, changes.LinesRemoved));
        Assert.Equal(TextDiff.MaxDiffLines, changes.Diff.Count(c => c == '\n'));
    }
}
