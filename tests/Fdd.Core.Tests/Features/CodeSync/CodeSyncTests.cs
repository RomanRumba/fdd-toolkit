using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Classes.Commands.AddEntry;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.CodeSync.Commands.RecordCodeSync;
using Fdd.Core.Features.CodeSync.Commands.RecordDeliveredFeature;
using Fdd.Core.Features.CodeSync.Queries.GetCodeSync;
using Fdd.Core.Features.FeatureSets.Queries.GetProgress;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.RecordFeatureFile;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.GetWorkItem;
using Fdd.Core.Settings;

namespace Fdd.Core.Tests.Features.CodeSync;

/// <summary>/sync-code: the last synced commit, and features whose code was built outside the toolkit.</summary>
public sealed class CodeSyncTests : IAsyncLifetime
{
    private const string PullRequest = "https://github.com/contoso/shop/pull/42";
    private static readonly string First = new('a', 40), Second = new('b', 40);
    private static readonly DateTime Merged = new(2026, 11, 2, 9, 30, 0, DateTimeKind.Utc);

    private CoreTestHost _host = null!;
    private Guid _owner, _developer, _agent;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", [.. BuiltInRoles.All.Select(r => r.Name)]);
        _developer = await _host.AddPerson("Dev", BuiltInRoles.Developer);
        _agent = await _host.AddAgent("Agent", [.. BuiltInRoles.All.Select(r => r.Name)]);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Each_sync_starts_where_the_last_one_ended()
    {
        Assert.False((await Synced()).Synced);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RecordCodeSyncCommand("main", "main", "Start."))).Error?.Kind);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new RecordCodeSyncCommand(First, "main", "Start.", Second))).Error?.Kind);
        Assert.True((await _host.Send(new RecordCodeSyncCommand(First.ToUpperInvariant(), "main", "Start."))).IsSuccess);

        // A sync that did not start from the last commit would skip what is between.
        var refused = await _host.Send(new RecordCodeSyncCommand(Second, "main", "Two features."));
        Assert.Contains(First, refused.Error!.Message);
        Assert.Contains("already", (await _host.Send(new RecordCodeSyncCommand(First, "main", "Again.", First))).Error!.Message);
        Assert.True((await _host.Send(new RecordCodeSyncCommand(Second, "main", "Two features.", First))).IsSuccess);

        var view = await Synced();
        Assert.Equal((Second, "main", "Two features.", "Pat Owner", 2), (view.Commit, view.Branch, view.Summary, view.SyncedBy, view.Syncs));
    }

    [Fact]
    public async Task Only_a_human_senior_or_owner_records_what_was_built_outside()
    {
        foreach (var person in new[] { _developer, _agent })
        {
            _host.ActAs(person);
            Assert.Equal(ErrorKind.Denied, (await _host.Send(Delivered("Print a receipt"))).Error?.Kind);
            Assert.Equal(ErrorKind.Denied, (await _host.Send(new RecordCodeSyncCommand(First, "main", "Start."))).Error?.Kind);
        }
    }

    [Fact]
    public async Task A_feature_built_outside_is_completed_at_its_merge_date_and_recorded_once()
    {
        var sale = (await _host.Send(new CreateClassCommand("Sale", null))).Value;
        var delivered = await _host.Send(Delivered("Print a receipt") with { OwnerClassId = sale });
        Assert.True(delivered.IsSuccess, delivered.ToString());

        var item = (await _host.Query(new GetWorkItemQuery(delivered.Value.WorkItemId))).Value;
        Assert.Equal((WorkItemStatus.Completed, PullRequest, 1), (item.Status, item.DeliveredIn, item.LatestVersion));
        var progress = Assert.Single((await _host.Query(new GetProgressQuery())).Value.SubjectAreas.SelectMany(a => a.Sets));
        Assert.Equal(100, progress.Percent);

        // Knowledge that the sync adds for it holds at once.
        var entry = await _host.Send(new AddEntryCommand(sale, EntryKind.Decision, "A receipt has a number.", "The tax rules.", item.Id, EntryAuthor.OwnerAgent));
        Assert.True(entry.IsSuccess, entry.ToString());

        Assert.Contains("recorded already", (await _host.Send(Delivered("print a receipt"))).Error!.Message);
        Assert.True((await _host.Send(Delivered("Email a receipt"))).IsSuccess); // another feature of the same pull request
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(Delivered("Later") with { DeliveredAt = _host.Clock.GetUtcNow().UtcDateTime.AddDays(1) })).Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await _host.Send(Delivered("Other") with { OwnerClassId = Guid.NewGuid() })).Error?.Kind);
    }

    [Fact]
    public async Task An_open_feature_that_the_code_delivers_is_completed_until_its_build_starts_here()
    {
        var id = (await _host.Send(new CreateFeatureCommand("Print a receipt", ""))).Value;
        await _host.Send(new SaveDraftCommand(id, "# The plan"));
        await _host.Send(new SubmitFeatureCommand(id, []));
        await _host.Send(new RecordFeatureFileCommand(id, "docs/features/todo/receipt.md"));
        await _host.Send(new ClaimJobCommand(id));

        var delivered = await _host.Send(Delivered(null) with { WorkItemId = id });

        Assert.True(delivered.IsSuccess, delivered.ToString());
        Assert.Equal("docs/features/todo/receipt.md", delivered.Value.FileToRemove);
        var item = (await _host.Query(new GetWorkItemQuery(id))).Value;
        Assert.Equal((WorkItemStatus.Completed, 2, null, null), (item.Status, item.LatestVersion, item.FeatureFilePath, item.ClaimedById));
        Assert.Contains("already", (await _host.Send(Delivered(null) with { WorkItemId = id })).Error!.Message);
    }

    private static RecordDeliveredFeatureCommand Delivered(string? title) => new(PullRequest, Merged, "# What the code does", title, "Short.");

    private async Task<CodeSyncView> Synced() => (await _host.Query(new GetCodeSyncQuery())).Value;
}
