using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.DismissFinding;
using Fdd.Core.Features.Analysis.Commands.RecordFindings;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.ListComments;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Settings;

namespace Fdd.Core.Tests.Features.Analysis;

/// <summary>/criticize: findings on an analysis, recorded by a fresh agent and decided on by a developer.</summary>
public sealed class CriticizeTests : IAsyncLifetime
{
    private CoreTestHost _host = null!;
    private Guid _author, _approver, _dev, _order;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        var owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _host.ActAs(owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam));
        _host.ActAs(_dev);
        _order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Findings_are_recorded_with_severity_and_evidence_and_wait_for_a_developer()
    {
        var id = await AnalyzedFeature();

        var recorded = await Record(id, new FindingInput(FindingSeverity.Major, "Refunds are not covered.", "Use case step 4"));

        Assert.True(recorded.IsSuccess, recorded.ToString());
        var finding = Assert.Single((await _host.Query(new ListCommentsQuery(id))).Value);
        Assert.Equal((CommentSource.Criticize, FindingSeverity.Major, "Use case step 4", false),
            (finding.Source, finding.Severity, finding.Evidence, finding.IsDismissed));
        var waiting = Assert.Single((await _host.Query(new ListSessionStartQuery())).FindingsToReview);
        Assert.Equal((id, "1 open finding(s) on the analysis"), (waiting.Id, waiting.Note));
    }

    [Fact]
    public async Task A_dismissed_finding_leaves_the_list_and_its_reason_is_on_record()
    {
        var id = await AnalyzedFeature();
        var findingId = (await Record(id, new FindingInput(FindingSeverity.Minor, "Naming differs from the model.", "Analysis section"))).Value[0];

        var dismissed = await _host.Send(new DismissFindingCommand(id, findingId, "The model name is being changed anyway."));

        Assert.True(dismissed.IsSuccess, dismissed.ToString());
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).FindingsToReview);
        var comments = (await _host.Query(new ListCommentsQuery(id))).Value;
        Assert.True(comments.Single(c => c.Id == findingId).IsDismissed);
        Assert.Contains(comments, c => c.Source == CommentSource.Person && c.Body.Contains("being changed anyway"));
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new DismissFindingCommand(id, findingId, "Again."))).Error?.Kind);
    }

    [Fact]
    public async Task A_fixed_finding_is_closed_and_the_thread_says_it_was_fixed()
    {
        var id = await AnalyzedFeature();
        var findingId = (await Record(id, new FindingInput(FindingSeverity.Minor, "No test for an empty file.", "Tests"))).Value[0];

        Assert.True((await _host.Send(new DismissFindingCommand(id, findingId, "Added the test.", Fixed: true))).IsSuccess);

        Assert.Empty((await _host.Query(new ListSessionStartQuery())).FindingsToReview);
        var comments = (await _host.Query(new ListCommentsQuery(id))).Value;
        Assert.Contains(comments, c => c.Source == CommentSource.Person && c.Body.StartsWith("Fixed finding") && c.Body.Contains("Added the test."));
    }

    [Fact]
    public async Task Analyzing_again_answers_the_earlier_findings()
    {
        var id = await AnalyzedFeature();
        await Record(id, new FindingInput(FindingSeverity.Major, "Refunds are not covered.", "Use case step 4"));

        _host.Clock.Now = _host.Clock.Now.AddHours(1);
        await Analyze(id);

        Assert.Empty((await _host.Query(new ListSessionStartQuery())).FindingsToReview);
    }

    [Fact]
    public async Task There_is_nothing_to_criticize_before_an_analysis()
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand("Print receipts", ""))).Value;
        _host.ActAs(_dev);

        Assert.Equal(ErrorKind.Conflict, (await Record(id, new FindingInput(FindingSeverity.Info, "X", "Y"))).Error?.Kind);
    }

    [Fact]
    public async Task Findings_need_evidence_and_come_only_from_checks()
    {
        var id = await AnalyzedFeature();

        Assert.Equal(ErrorKind.Invalid, (await Record(id, new FindingInput(FindingSeverity.Major, "Something is off.", " "))).Error?.Kind);
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RecordFindingsCommand(id, CommentSource.Person,
            [new FindingInput(FindingSeverity.Info, "X", "Y")]))).Error?.Kind);
        _host.ActAs(_author);
        Assert.Equal(ErrorKind.Denied, (await Record(id, new FindingInput(FindingSeverity.Info, "X", "Y"))).Error?.Kind);
    }

    [Fact]
    public async Task Only_findings_can_be_dismissed()
    {
        var id = await AnalyzedFeature();
        var comment = (await _host.Send(new AddCommentCommand(id, "Looks good to me."))).Value;

        Assert.Equal(ErrorKind.NotFound, (await _host.Send(new DismissFindingCommand(id, comment, "No."))).Error?.Kind);
    }

    private async Task<Guid> AnalyzedFeature()
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand("Apply a discount to an order", ""))).Value;
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await Analyze(id);
        return id;
    }

    private async Task Analyze(Guid id)
    {
        _host.ActAs(_dev);
        var saved = await _host.Send(new SaveAnalysisCommand(id,
            [new RequirementInput(RequirementKind.Functional, "Apply a percentage discount.")],
            _order, [_order], [], [], Difficulty.Low, 0.1, "Only Order."));
        Assert.True(saved.IsSuccess, saved.ToString());
    }

    private Task<Result<IReadOnlyList<Guid>>> Record(Guid id, params FindingInput[] findings) =>
        _host.Send(new RecordFindingsCommand(id, CommentSource.Criticize, findings));
}
