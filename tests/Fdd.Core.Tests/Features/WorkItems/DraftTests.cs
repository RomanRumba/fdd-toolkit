using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Approvals.Commands.CloseAsRejected;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Documents.Queries.GetDocumentVersion;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.FindSimilarRejected;
using Fdd.Core.Settings;

namespace Fdd.Core.Tests.Features.WorkItems;

public sealed class DraftTests : IAsyncLifetime
{
    private CoreTestHost _host = null!;
    private Guid _owner, _author, _other;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _other = await _host.AddPerson("Alex Other", BuiltInRoles.Stakeholder);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Each_save_is_a_new_version_and_the_latest_is_read_back()
    {
        var id = await Create("Calculate the total of a sale");

        Assert.Equal(1, (await Save(id, "# Draft\n\n## Open questions\n- Taxes?")).Value);
        Assert.Equal(2, (await Save(id, "# Draft\n\n## Open questions\nNone.")).Value);

        var latest = (await _host.Query(new GetDocumentVersionQuery(id))).Value;
        Assert.Equal((2, 2), (latest.Version, latest.LatestVersion));
        Assert.Contains("None.", latest.Content);
        var first = (await _host.Query(new GetDocumentVersionQuery(id, 1))).Value;
        Assert.Contains("Taxes?", first.Content);
    }

    [Fact]
    public async Task Saving_unchanged_content_adds_no_version()
    {
        var id = await Create("Calculate the total of a sale");
        await Save(id, "same");

        Assert.Equal(1, (await Save(id, "same")).Value);
        Assert.Equal(1, (await _host.Query(new GetDocumentVersionQuery(id))).Value.LatestVersion);
    }

    [Fact]
    public async Task Only_the_author_saves_and_only_while_it_is_a_draft()
    {
        var id = await Create("Calculate the total of a sale");

        _host.ActAs(_other);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new SaveDraftCommand(id, "mine now"))).Error?.Kind);

        _host.ActAs(_author);
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_other)]));
        Assert.Equal(ErrorKind.Conflict, (await Save(id, "too late")).Error?.Kind);
    }

    [Fact]
    public async Task An_empty_draft_is_refused()
    {
        var id = await Create("Calculate the total of a sale");

        Assert.Equal(ErrorKind.Invalid, (await Save(id, "  ")).Error?.Kind);
    }

    [Fact]
    public async Task A_feature_without_a_draft_says_so()
    {
        var id = await Create("Calculate the total of a sale");

        var result = await _host.Query(new GetDocumentVersionQuery(id));

        Assert.Equal(ErrorKind.NotFound, result.Error?.Kind);
        Assert.Contains("no saved document", result.Error!.Message);
    }

    [Fact]
    public async Task Similar_rejected_ideas_are_found_and_ranked()
    {
        var receipts = await Reject("Email receipts to customers", "Send the receipt by email after each sale.");
        await Reject("Print shelf labels", "Print price labels for the shelves.");
        await Create("Email receipts in another language"); // not rejected: never returned

        _host.ActAs(_author);
        var matches = await _host.Query(new FindSimilarRejectedQuery("Send customers their receipt by email"));

        var best = Assert.Single(matches);
        Assert.Equal(receipts, best.Id);
        Assert.Equal("Duplicate of the e-receipt project.", best.RejectionReason);
        Assert.True(best.Score > 0.3, $"score {best.Score}");
    }

    [Fact]
    public async Task An_idea_with_no_overlap_finds_nothing()
    {
        await Reject("Print shelf labels", "Print price labels for the shelves.");

        Assert.Empty(await _host.Query(new FindSimilarRejectedQuery("Calculate loyalty points")));
    }

    private async Task<Guid> Create(string title)
    {
        _host.ActAs(_author);
        return (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
    }

    private Task<Result<int>> Save(Guid id, string content)
    {
        _host.ActAs(_author);
        return _host.Send(new SaveDraftCommand(id, content));
    }

    private async Task<Guid> Reject(string title, string description)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, description))).Value;
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_other)]));
        _host.ActAs(_other);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Rejected, "Duplicate of the e-receipt project."));
        _host.ActAs(_author);
        Assert.True((await _host.Send(new CloseAsRejectedCommand(id, "Duplicate of the e-receipt project."))).IsSuccess);
        return id;
    }
}
