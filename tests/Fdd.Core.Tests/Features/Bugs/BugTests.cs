using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Bugs.Commands.AnswerReporterQuestion;
using Fdd.Core.Features.Bugs.Commands.AskReporter;
using Fdd.Core.Features.Bugs.Commands.AssessBug;
using Fdd.Core.Features.Bugs.Commands.FinishFix;
using Fdd.Core.Features.Bugs.Commands.RecordBugVerdict;
using Fdd.Core.Features.Bugs.Commands.ReportBug;
using Fdd.Core.Features.Bugs.Commands.SaveBugReport;
using Fdd.Core.Features.Bugs.Queries.FindSimilarBugs;
using Fdd.Core.Features.Bugs.Queries.GetBug;
using Fdd.Core.Features.Classes.Commands.AddEntry;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Connections.Commands.AddConnection;
using Fdd.Core.Features.Connections.Queries.GetExternalItem;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Integrations;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Fdd.Core.Tests.Integrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fdd.Core.Tests.Features.Bugs;

public sealed class BugTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Report = "# Total ignores the discount on refunds\n\n## Steps to reproduce\n1. Refund a discounted order.";

    private readonly FakeTracker _tracker = new();
    private CoreTestHost _host = null!;
    private Guid _owner, _reporter, _other, _dev, _dev2, _order;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IEncryptionKeyProvider>(FixedKey.Random()));
            services.RemoveAll<IExternalTracker>();
            services.AddSingleton<IExternalTracker>(_tracker);
        });
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _reporter = await _host.AddPerson("Sam Reporter", BuiltInRoles.Stakeholder);
        _other = await _host.AddPerson("Alex Other", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _dev2 = await _host.AddPerson("Eli Developer", BuiltInRoles.Developer);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam));
        _host.ActAs(_dev);
        _order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_question_to_the_reporter_holds_the_bug_until_they_answer()
    {
        var id = await Reported("Total ignores the discount on refunds", Severity.Critical);
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));

        var asked = await _host.Send(new AskReporterCommand(id, "Which payment method did the refunded order use?"));
        Assert.True(asked.IsSuccess, asked.ToString());

        // The bug waits: the claim is gone, nobody can claim or assess it, and the asker sees that it waits.
        var bug = await Bug(id);
        Assert.Equal(("Which payment method did the refunded order use?", "Dana Developer"), (bug.QuestionForReporter!.Question, bug.QuestionForReporter.AskedBy));
        _host.ActAs(_dev2);
        var claim = await _host.Send(new ClaimJobCommand(id));
        Assert.Equal(ErrorKind.Conflict, claim.Error?.Kind);
        Assert.Contains("waits for the reporter's answer", claim.Error!.Message);
        Assert.DoesNotContain((await _host.Query(new ListSessionStartQuery())).BugWork, w => w.Id == id);
        _host.ActAs(_dev);
        Assert.Equal(ErrorKind.Conflict, (await Assess(id)).Error?.Kind);
        Assert.Equal("critical: waiting for the reporter's answer",
            Assert.Single((await _host.Query(new ListSessionStartQuery())).BugWork, w => w.Id == id).Note);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new AskReporterCommand(id, "And the amount?"))).Error?.Kind); // one at a time

        // The reporter sees the question; someone else cannot answer it.
        _host.ActAs(_reporter);
        var question = Assert.Single((await _host.Query(new ListSessionStartQuery())).QuestionsForYou);
        Assert.Equal((id, "question about your bug: Which payment method did the refunded order use?"), (question.Id, question.Note));
        _host.ActAs(_other);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new AnswerReporterQuestionCommand(id, "Cash."))).Error?.Kind);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).QuestionsForYou);

        _host.ActAs(_reporter);
        Assert.True((await _host.Send(new AnswerReporterQuestionCommand(id, "A gift card."))).IsSuccess);

        Assert.Null((await Bug(id)).QuestionForReporter);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).QuestionsForYou);
        var comments = await _host.Db(db => db.WorkItemComments.Where(c => c.WorkItemId == id).Select(c => c.Body).ToListAsync(Ct));
        Assert.Contains("Question for the reporter: Which payment method did the refunded order use?", comments);
        Assert.Contains("Answer from the reporter: A gift card.", comments);
        var events = await _host.Db(db => db.OutboxMessages.Where(m => m.Type.StartsWith("BugQuestion")).Select(m => m.Type).ToListAsync(Ct));
        Assert.Equal(["BugQuestionAnswered", "BugQuestionAsked"], events.Order());

        // Back in the queue: the developer claims it again and assesses it.
        _host.ActAs(_dev2);
        Assert.Equal("critical: to assess", Assert.Single((await _host.Query(new ListSessionStartQuery())).BugWork, w => w.Id == id).Note);
        _host.ActAs(_dev);
        Assert.Equal("assess", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.True((await Assess(id)).IsSuccess);
    }

    [Fact]
    public async Task A_developer_can_answer_for_the_reporter_and_only_while_assessing_or_fixing()
    {
        var id = await Reported("Receipt shows the wrong date", Severity.Minor);
        _host.ActAs(_dev);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new AskReporterCommand(id, "Which time zone?"))).Error?.Kind); // not claimed yet
        await _host.Send(new ClaimJobCommand(id));
        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new AskReporterCommand(id, " "))).Error?.Kind);
        Assert.True((await _host.Send(new AskReporterCommand(id, "Which time zone is the till in?"))).IsSuccess);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new FinishFixCommand(id, "x"))).Error?.Kind);

        _host.ActAs(_dev2);
        Assert.True((await _host.Send(new AnswerReporterQuestionCommand(id, "Sam said on the phone: UTC+1."))).IsSuccess);

        var comments = await _host.Db(db => db.WorkItemComments.Where(c => c.WorkItemId == id).Select(c => c.Body).ToListAsync(Ct));
        Assert.Contains("Answer for the reporter: Sam said on the phone: UTC+1.", comments);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new AnswerReporterQuestionCommand(id, "Again."))).Error?.Kind);
    }

    [Fact]
    public async Task A_reported_bug_keeps_its_report_and_waits_for_developers_critical_first()
    {
        var minor = await Reported("Receipt shows the wrong date", Severity.Minor);
        var critical = await Reported("Total ignores the discount on refunds", Severity.Critical);

        var bug = await Bug(critical);
        Assert.Equal((WorkItemStatus.Reported, Severity.Critical, 1, "Sam Reporter"), (bug.Status, bug.Severity, bug.ReportVersion, bug.Reporter));
        Assert.Contains("Steps to reproduce", bug.Report);
        Assert.Matches("^FDD-[0-9a-f]{8}$", bug.Ref);

        _host.ActAs(_dev);
        var work = (await _host.Query(new ListSessionStartQuery())).BugWork;
        Assert.Equal([critical, minor], work.Select(w => w.Id));
        Assert.Equal("critical: to assess", work[0].Note);
    }

    [Fact]
    public async Task A_bug_from_a_tracker_item_is_linked_to_it_and_cannot_be_reported_twice()
    {
        _host.ActAs(_owner);
        var ado = (await _host.Send(new AddConnectionCommand("ado", ServiceTypes.AzureDevOps, "https://dev.azure.com/x",
            ConnectionAuthType.PersonalAccessToken, null, "pat"))).Value;
        _tracker.Items["4711"] = new ExternalIssue("4711", "Refund total wrong", "Customers complain.", "1. Refund an order", "Active", "https://ado/4711");

        _host.ActAs(_reporter);
        var issue = await _host.Query(new GetExternalItemQuery(ado, "4711"));
        Assert.Equal(("Refund total wrong", "1. Refund an order"), (issue.Value.Title, issue.Value.ReproSteps));
        Assert.Equal(ErrorKind.NotFound, (await _host.Query(new GetExternalItemQuery(ado, "9999"))).Error?.Kind);

        var id = (await _host.Send(new ReportBugCommand("Refund total wrong", "From ticket 4711.", Report, Severity.Minor, null, ado, "4711"))).Value;
        Assert.Equal(("ado", "4711"), ((await Bug(id)).ExternalLinks.Single().Connection, (await Bug(id)).ExternalLinks.Single().ExternalId));

        var again = await _host.Send(new ReportBugCommand("Same ticket", "", Report, Severity.Minor, null, ado, "4711"));
        Assert.Equal(ErrorKind.Conflict, again.Error?.Kind);
        Assert.Contains("Refund total wrong", again.Error!.Message);
    }

    [Fact]
    public async Task Assessing_records_the_cause_and_flags_a_likely_core_fix()
    {
        var id = await Reported("Total ignores the discount on refunds", Severity.Minor);
        _host.ActAs(_dev);

        var claim = await _host.Send(new ClaimJobCommand(id));
        Assert.Equal(("assess", WorkItemStatus.Assessing), (claim.Value.Job, (await Bug(id)).Status));

        var assessed = await Assess(id, likelihood: 0.9, new ProposedSchemaChange(_order, "Add Order.RefundedDiscount", SchemaImpact.Small));
        Assert.Equal(CoreOutcome.Flagged, assessed.Value);

        var bug = await Bug(id);
        Assert.Equal((WorkItemStatus.Fixing, Severity.Critical, "Refund path skips OrderTotals."), (bug.Status, bug.Severity, bug.Assessment));
        Assert.Equal("Order", bug.Owner!.Name);
        Assert.Equal(SchemaChangeStatus.Confirmed, Assert.Single(bug.SchemaChanges).Status);
        Assert.True(await _host.Db(db => db.OutboxMessages.AnyAsync(m => m.Type == "CoreFeatureFlagged", Ct)));
    }

    [Fact]
    public async Task A_bug_claim_has_no_feature_file_and_a_claim_for_another_job_is_refused()
    {
        var id = await Reported("Total ignores the discount on refunds", Severity.Minor);
        _host.ActAs(_dev);

        Assert.Contains("The waiting job is 'assess', not 'fix'", (await _host.Send(new ClaimJobCommand(id, Job: "fix"))).Error!.Message);
        var claim = (await _host.Send(new ClaimJobCommand(id, Job: "assess"))).Value;

        Assert.Equal((null, false, null, null), (claim.FeatureFilePath, claim.FileAlreadyRecorded, claim.DocumentVersion, claim.DocumentContent));
    }

    [Fact]
    public async Task Project_owners_see_open_critical_bugs()
    {
        var critical = await Reported("Refunds lose money", Severity.Critical);
        await Reported("A label is wrong", Severity.Minor);

        _host.ActAs(_owner);
        var listed = (await _host.Query(new ListSessionStartQuery())).CriticalBugsOpen;

        Assert.Equal((critical, "critical bug: reported"), (Assert.Single(listed).Id, listed[0].Note));
    }

    [Fact]
    public async Task A_developer_who_reported_the_bug_sees_the_fix_to_check_once()
    {
        _host.ActAs(_dev2);
        var id = (await _host.Send(new ReportBugCommand("Receipt shows the wrong date", "Short summary.", Report, Severity.Minor))).Value;
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        Assert.True((await Assess(id)).IsSuccess);
        await _host.Send(new ClaimJobCommand(id));
        Assert.True((await _host.Send(new FinishFixCommand(id, "The date is local now."))).IsSuccess);

        _host.ActAs(_dev2);
        var start = await _host.Query(new ListSessionStartQuery());
        Assert.Contains(start.YourBugsToVerify, w => w.Id == id);
        Assert.DoesNotContain(start.BugWork, w => w.Id == id);

        _host.ActAs(_dev);
        Assert.Contains((await _host.Query(new ListSessionStartQuery())).BugWork, w => w.Id == id && w.Note == "critical: fixed, to test");
    }

    [Fact]
    public async Task A_fix_goes_to_the_reporter_for_testing_and_a_partial_fix_goes_back_to_assessment()
    {
        var id = await Fixed("Total ignores the discount on refunds");

        _host.ActAs(_reporter);
        var toVerify = Assert.Single((await _host.Query(new ListSessionStartQuery())).YourBugsToVerify);
        Assert.Contains("OrderTotals now handles refunds", toVerify.Note);

        Assert.Equal(ErrorKind.Invalid, (await _host.Send(new RecordBugVerdictCommand(id, WorkItemStatus.Partial, " "))).Error?.Kind);
        Assert.True((await _host.Send(new RecordBugVerdictCommand(id, WorkItemStatus.Partial, "Partial refunds are still wrong."))).IsSuccess);
        Assert.Equal(WorkItemStatus.Partial, (await Bug(id)).Status);

        _host.ActAs(_dev2);
        Assert.Contains((await _host.Query(new ListSessionStartQuery())).BugWork, w => w.Id == id && w.Note!.Contains("assess again"));
        await _host.Send(new ClaimJobCommand(id));
        Assert.Equal(WorkItemStatus.Assessing, (await Bug(id)).Status);
    }

    [Fact]
    public async Task A_verified_fix_closes_the_bug_and_activates_its_owner_entries()
    {
        var id = await Fixed("Total ignores the discount on refunds");
        _host.ActAs(_dev);
        await _host.Send(new AddEntryCommand(_order, EntryKind.Note, "Refunds go through OrderTotals.", "The bug.", id, EntryAuthor.OwnerAgent));

        _host.ActAs(_reporter);
        Assert.True((await _host.Send(new RecordBugVerdictCommand(id, WorkItemStatus.Verified, null))).IsSuccess);

        Assert.Equal(WorkItemStatus.Verified, (await Bug(id)).Status);
        Assert.Equal(EntryStatus.Active, await _host.Db(db => db.ClassNotes.Select(n => n.Status).SingleAsync(Ct)));
        _host.ActAs(_dev);
        Assert.DoesNotContain((await _host.Query(new ListSessionStartQuery())).BugWork, w => w.Id == id);
    }

    [Fact]
    public async Task Only_the_reporter_or_a_developer_gives_the_verdict_or_changes_the_report()
    {
        var id = await Fixed("Total ignores the discount on refunds");

        _host.ActAs(_other);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new RecordBugVerdictCommand(id, WorkItemStatus.Verified, null))).Error?.Kind);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new SaveBugReportCommand(id, "Mine now."))).Error?.Kind);

        _host.ActAs(_reporter);
        Assert.Equal(2, (await _host.Send(new SaveBugReportCommand(id, Report + "\n\n## Evidence\nScreenshot."))).Value);
        _host.ActAs(_dev2);
        Assert.True((await _host.Send(new RecordBugVerdictCommand(id, WorkItemStatus.Verified, null))).IsSuccess);
        Assert.Equal(ErrorKind.Conflict, (await _host.Send(new SaveBugReportCommand(id, "Late."))).Error?.Kind);
    }

    [Fact]
    public async Task Stakeholders_report_but_only_developers_assess_and_fix()
    {
        var id = await Reported("Total ignores the discount on refunds", Severity.Minor);
        _host.ActAs(_reporter);

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ClaimJobCommand(id))).Error?.Kind);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new FinishFixCommand(id, "x"))).Error?.Kind);
    }

    [Fact]
    public async Task Similar_bugs_are_found_before_reporting_again()
    {
        var refunds = await Reported("Total ignores the discount on refunds", Severity.Minor);
        await Reported("Receipt shows the wrong date", Severity.Minor);

        var matches = await _host.Query(new FindSimilarBugsQuery("The refund total does not apply the discount"));

        Assert.Equal(refunds, matches[0].Id);
    }

    [Fact]
    public async Task A_bug_about_a_feature_that_does_not_exist_is_refused()
    {
        _host.ActAs(_reporter);

        var result = await _host.Send(new ReportBugCommand("X", "", Report, Severity.Minor, Guid.CreateVersion7()));

        Assert.Equal(ErrorKind.NotFound, result.Error?.Kind);
    }

    // ---- Helpers ----

    private async Task<Guid> Reported(string title, Severity severity)
    {
        _host.ActAs(_reporter);
        var reported = await _host.Send(new ReportBugCommand(title, "Short summary.", Report, severity));
        Assert.True(reported.IsSuccess, reported.ToString());
        return reported.Value;
    }

    private Task<Result<CoreOutcome>> Assess(Guid id, double likelihood = 0.1, params ProposedSchemaChange[] changes) =>
        _host.Send(new AssessBugCommand(id, "Refund path skips OrderTotals.", Severity.Critical, _order, [_order], changes, likelihood, "Order feeds invoicing."));

    /// <summary>Reported, assessed and fixed by the first developer; waiting for testing.</summary>
    private async Task<Guid> Fixed(string title)
    {
        var id = await Reported(title, Severity.Minor);
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        Assert.True((await Assess(id)).IsSuccess);
        Assert.Equal("fix", (await _host.Send(new ClaimJobCommand(id))).Value.Job);
        Assert.True((await _host.Send(new FinishFixCommand(id, "OrderTotals now handles refunds."))).IsSuccess);
        Assert.Equal(WorkItemStatus.Testing, (await Bug(id)).Status);
        return id;
    }

    private async Task<BugView> Bug(Guid id) => (await _host.Query(new GetBugQuery(id))).Value;
}
