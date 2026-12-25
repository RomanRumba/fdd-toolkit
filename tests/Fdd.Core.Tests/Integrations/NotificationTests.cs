using System.Net;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Bugs.Commands.AnswerReporterQuestion;
using Fdd.Core.Features.Bugs.Commands.AskReporter;
using Fdd.Core.Features.Bugs.Commands.ReportBug;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Connections.Commands.AddConnection;
using Fdd.Core.Features.Connections.Commands.SendTestNotification;
using Fdd.Core.Features.Connections.Commands.SetNotificationRules;
using Fdd.Core.Features.Connections.Commands.SetSyncMapping;
using Fdd.Core.Features.People.Commands.UpdatePerson;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Integrations;
using Fdd.Core.Integrations.Slack;
using Fdd.Core.Outbox;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fdd.Core.Tests.Integrations;

public sealed class NotificationTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Rules =
        """
        {"messages":{
          "feature-submitted":"{author} asks for your approval: {title}",
          "decision-recorded":"{by} {decision} \"{title}\". {reason}",
          "feature-accepted":"\"{title}\" is accepted.",
          "core-feature-flagged":"\"{title}\" likely touches the core ({likelihood}): {reasons}",
          "bug-question-asked":"{by} asks about \"{title}\": {question}",
          "bug-question-answered":"{by} answered about \"{title}\": {answer}",
          "code-reviewed":"{by} reviewed \"{title}\".",
          "agent-work-ready":"An agent built \"{title}\". Confirm it.",
          "agent-escalated":"Agents failed \"{title}\".",
          "feature-completed":"\"{title}\" is done.",
          "human-review-needed":"Decide the {gate} of \"{title}\": {reason}"
        }}
        """;

    private readonly FakeChannel _channel = new();
    private readonly FakeTracker _tracker = new();
    private CoreTestHost _host = null!;
    private Guid _owner, _author, _approver, _senior, _dev, _quiet, _slack;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IEncryptionKeyProvider>(FixedKey.Random()));
            services.RemoveAll<INotificationChannel>();
            services.AddSingleton<INotificationChannel>(_channel);
            services.RemoveAll<IExternalTracker>();
            services.AddSingleton<IExternalTracker>(_tracker);
        });
        _owner = await Person("Pat Owner", "U-PAT", BuiltInRoles.ProjectOwner);
        _author = await Person("Sam Author", "U-SAM", BuiltInRoles.Stakeholder);
        _approver = await Person("Alex Approver", "U-ALEX", BuiltInRoles.Stakeholder);
        _senior = await Person("Chris Senior", "U-CHRIS", BuiltInRoles.SeniorDeveloper);
        _dev = await Person("Dana Developer", "U-DANA", BuiltInRoles.Developer);
        _quiet = await Person("Quinn Quiet", null, BuiltInRoles.Developer);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.SmallTeam));
        _slack = (await _host.Send(new AddConnectionCommand("slack", ServiceTypes.Slack, "", ConnectionAuthType.ApiKey, null, "xoxb-1"))).Value;
        Assert.True((await _host.Send(new SetNotificationRulesCommand(_slack, Rules))).IsSuccess);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_question_tells_the_reporter_and_the_answer_tells_the_developer_who_asked()
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new ReportBugCommand("Receipt shows the wrong date", "Short.", "# Steps", Severity.Minor))).Value;
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await Sync();
        _channel.Sent.Clear();

        Assert.True((await _host.Send(new AskReporterCommand(id, "Which time zone is the till in?"))).IsSuccess);
        await Sync();
        Assert.Equal(("U-SAM", "Dana Developer asks about \"Receipt shows the wrong date\": Which time zone is the till in?"), Assert.Single(_channel.Sent));
        _channel.Sent.Clear();

        _host.ActAs(_author);
        Assert.True((await _host.Send(new AnswerReporterQuestionCommand(id, "UTC+1."))).IsSuccess);
        await Sync();
        Assert.Equal(("U-DANA", "Sam Author answered about \"Receipt shows the wrong date\": UTC+1."), Assert.Single(_channel.Sent));
    }

    [Fact]
    public async Task Submitting_tells_the_named_approvers_and_the_holders_of_named_roles()
    {
        await Submitted("Calculate the total of a sale", ApproverRef.Person(_approver),
            ApproverRef.Role(CoreTestHost.RoleId(BuiltInRoles.SeniorDeveloper)));

        Assert.Equal(["U-ALEX", "U-CHRIS"], _channel.Sent.Select(s => s.Address).Order());
        Assert.All(_channel.Sent, s => Assert.Equal("Sam Author asks for your approval: Calculate the total of a sale", s.Text));
    }

    [Fact]
    public async Task A_decision_tells_the_author_and_acceptance_tells_the_author_and_the_developers()
    {
        var id = await Submitted("Calculate the total of a sale", ApproverRef.Person(_approver));
        _channel.Sent.Clear();

        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, "Looks good."));
        await Sync();

        Assert.Contains(("U-SAM", "Alex Approver approved \"Calculate the total of a sale\". Looks good."), _channel.Sent);
        var accepted = _channel.Sent.Where(s => s.Text.Contains("is accepted")).Select(s => s.Address).Order().ToList();
        Assert.Equal(["U-CHRIS", "U-DANA", "U-SAM"], accepted); // Quinn has no address; Alex caused it
    }

    [Fact]
    public async Task Nobody_is_told_about_their_own_action()
    {
        // The author holds the role named as approver, but is never asked to approve their own feature.
        await Submitted("Calculate the total of a sale", ApproverRef.Role(CoreTestHost.RoleId(BuiltInRoles.Stakeholder)), ApproverRef.Person(_approver));

        Assert.DoesNotContain(_channel.Sent, s => s.Address == "U-SAM" && s.Text.Contains("asks for your approval"));
    }

    [Fact]
    public async Task Events_without_a_message_send_nothing()
    {
        _host.ActAs(_author);
        await _host.Send(new CreateFeatureCommand("Print receipts", ""));

        await Sync();

        Assert.Empty(_channel.Sent);
    }

    [Fact]
    public async Task People_marked_for_core_features_hear_when_one_is_flagged()
    {
        _host.ActAs(_owner);
        await _host.Send(new UpdatePersonCommand(_owner, null, null, null, true));
        var id = await Submitted("Change how totals are stored", ApproverRef.Person(_approver));
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        await Sync();
        _host.ActAs(_dev);
        var order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")],
            order, [order], [], [], Difficulty.Hard, 0.9, "Order feeds invoicing."));
        _channel.Sent.Clear();

        await Sync();

        Assert.Equal([("U-PAT", "\"Change how totals are stored\" likely touches the core (0.9): Order feeds invoicing.")], _channel.Sent);
    }

    [Fact]
    public async Task Messages_go_out_once_even_when_other_work_on_the_event_is_retried()
    {
        _host.ActAs(_owner);
        var ado = (await _host.Send(new AddConnectionCommand("ado", ServiceTypes.AzureDevOps, "https://dev.azure.com/x", ConnectionAuthType.PersonalAccessToken, null, "pat"))).Value;
        await _host.Send(new SetSyncMappingCommand(ado, """{"project":"P","workItemType":"User Story","fields":{"title":"System.Title"},"syncFrom":"WaitingForApproval"}"""));
        _tracker.FailWith = new ExternalSyncException("down");

        await Submitted("Calculate the total of a sale", ApproverRef.Person(_approver));
        await Sync();
        await Sync();

        Assert.Single(_channel.Sent, s => s.Text.Contains("asks for your approval"));
    }

    [Fact]
    public async Task An_undeliverable_message_never_fails_the_event()
    {
        _channel.Fail = true;

        await Submitted("Calculate the total of a sale", ApproverRef.Person(_approver));

        var unprocessed = await _host.Db(db => db.OutboxMessages.Where(m => m.ProcessedAt == null).Select(m => m.Type + ": " + m.LastError).ToListAsync(Ct));
        Assert.True(unprocessed.Count == 0, string.Join(" | ", unprocessed));
    }

    [Fact]
    public async Task One_channel_is_active_per_project()
    {
        _host.ActAs(_owner);
        var other = (await _host.Send(new AddConnectionCommand("slack-2", ServiceTypes.Slack, "", ConnectionAuthType.ApiKey, null, "xoxb-2"))).Value;

        await _host.Send(new SetNotificationRulesCommand(other, Rules));

        var active = await _host.Db(db => db.ExternalConnections.Where(c => c.NotificationRules != null).Select(c => c.Id).ToListAsync(Ct));
        Assert.Equal([other], active);
    }

    [Theory]
    [InlineData("""{"messages":{"feature-exploded":"x"}}""", "Unknown event")]
    [InlineData("""{"messages":{"feature-submitted":"{title} by {nobody}"}}""", "Unknown placeholder")]
    [InlineData("""{"messages":{}}""", "no events")]
    [InlineData("not json", "not valid")]
    public async Task Bad_rules_are_refused(string rules, string message)
    {
        _host.ActAs(_owner);

        var result = await _host.Send(new SetNotificationRulesCommand(_slack, rules));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
        Assert.Contains(message, result.Error!.Message);
    }

    [Fact]
    public async Task A_test_message_goes_to_the_caller_and_needs_an_address()
    {
        _host.ActAs(_dev);
        var sent = await _host.Send(new SendTestNotificationCommand());
        Assert.True(sent.IsSuccess, sent.ToString());
        Assert.Equal("U-DANA", Assert.Single(_channel.Sent).Address);

        _host.ActAs(_quiet);
        Assert.Contains("no notification address", (await _host.Send(new SendTestNotificationCommand())).Error!.Message);
    }

    [Fact]
    public async Task Slack_messages_are_posted_with_the_bot_token_and_refusals_are_reported()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.OK, """{"ok":true}""");
        http.Reply(HttpStatusCode.OK, """{"ok":false,"error":"channel_not_found"}""");
        var slack = new SlackChannel(new HttpClient(http));
        var connection = new TrackerConnection("", ConnectionAuthType.ApiKey, new Credentials(null, "xoxb-secret"));

        await slack.SendAsync(connection, "U-SAM", "Hello", Ct);
        var refused = await Assert.ThrowsAsync<ExternalSyncException>(() => slack.SendAsync(connection, "U-NOPE", "Hello", Ct));

        var request = http.Requests[0];
        Assert.Equal(("https://slack.com/api/chat.postMessage", "Bearer xoxb-secret"), (request.Url, request.Authorization));
        Assert.Contains("\"channel\":\"U-SAM\"", request.Body);
        Assert.Contains("channel_not_found", refused.Message);
        Assert.DoesNotContain("xoxb", refused.Message);
    }

    private async Task<Guid> Person(string name, string? address, params string[] roles)
    {
        var id = await _host.AddPerson(name, roles);
        if (address is not null)
            await _host.Db(async db =>
            {
                var settings = new Fdd.Core.Domain.People.MemberSettings(_host.ProjectId, id);
                settings.Update(address, null);
                db.MemberSettings.Add(settings);
                await db.SaveChangesAsync(Ct);
            });
        return id;
    }

    [Fact]
    public async Task A_passed_review_of_an_agents_build_tells_the_human_developers_and_not_the_agent()
    {
        var agent = await _host.AddAgent("Build Agent", BuiltInRoles.Developer);
        var human = await Submitted("Apply a discount to an order", ApproverRef.Person(_approver));
        var agents = await Submitted("Print a receipt", ApproverRef.Person(_approver));
        _channel.Sent.Clear();

        await Reviewed(human, builtBy: _dev, passed: true);
        Assert.Equal([("U-DANA", "Chris Senior reviewed \"Apply a discount to an order\".")], _channel.Sent);
        _channel.Sent.Clear();

        await Reviewed(agents, builtBy: agent, passed: true);
        // The reviewer (Chris) caused it; Quinn has no address; the agent is never told.
        Assert.Equal([("U-DANA", "An agent built \"Print a receipt\". Confirm it.")], _channel.Sent);
        _channel.Sent.Clear();

        await _host.Db(async db =>
        {
            db.Settings.Add(new Fdd.Core.Domain.Projects.Setting(_host.ProjectId, "agents.complete-feature", "true"));
            await db.SaveChangesAsync(Ct);
        });
        await Reviewed(agents, builtBy: agent, passed: true); // an agent completes it: no human is waited for
        Assert.Empty(_channel.Sent);

        await Reviewed(agents, builtBy: agent, passed: false); // below agents.max-review-rounds: nobody is told
        Assert.Empty(_channel.Sent);
    }

    [Fact]
    public async Task A_panel_that_asks_for_a_human_tells_the_human_senior_developers_and_project_owners()
    {
        var agent = await _host.AddAgent("Panel Agent", BuiltInRoles.SeniorDeveloper, BuiltInRoles.ProjectOwner);
        var id = await Submitted("Print a receipt", ApproverRef.Person(_approver));
        _channel.Sent.Clear();

        await _host.Db(async db =>
        {
            db.OutboxMessages.Add(new OutboxMessage(_host.ProjectId, "HumanReviewRequested", System.Text.Json.JsonSerializer.Serialize(new
            {
                workItemId = id, projectId = _host.ProjectId, gate = "design review", reason = "It needs a new queue.", byId = agent,
            })));
            await db.SaveChangesAsync(Ct);
        });
        await Sync();

        const string text = "Decide the design review of \"Print a receipt\": It needs a new queue.";
        Assert.Equal([("U-CHRIS", text), ("U-PAT", text)], _channel.Sent.Order());
    }

    [Fact]
    public async Task A_completed_feature_tells_its_author_or_the_human_project_owners_when_an_agent_wrote_it()
    {
        var agent = await _host.AddAgent("Loop Agent", BuiltInRoles.Developer, BuiltInRoles.ProjectOwner);
        var humans = await Submitted("Apply a discount to an order", ApproverRef.Person(_approver));
        var agents = await Submitted("Print a receipt", ApproverRef.Person(_approver));
        await _host.Db(db => db.WorkItems.Where(w => w.Id == agents).ExecuteUpdateAsync(s => s.SetProperty(w => w.AuthorId, agent), Ct));
        _channel.Sent.Clear();

        await Completed(humans, by: agent);
        Assert.Equal([("U-SAM", "\"Apply a discount to an order\" is done.")], _channel.Sent);
        _channel.Sent.Clear();

        await Completed(agents, by: agent);
        Assert.Equal([("U-PAT", "\"Print a receipt\" is done.")], _channel.Sent);
        _channel.Sent.Clear();

        await Completed(agents, by: _owner); // nobody is told about their own action
        Assert.Empty(_channel.Sent);
    }

    /// <summary>The completion of a feature as the domain raises it, sent through the outbox.</summary>
    private async Task Completed(Guid id, Guid by)
    {
        await _host.Db(async db =>
        {
            db.OutboxMessages.Add(new OutboxMessage(_host.ProjectId, "StatusChanged", System.Text.Json.JsonSerializer.Serialize(new
            {
                workItemId = id, projectId = _host.ProjectId, from = "InReview", to = "Completed", changedById = by,
            })));
            await db.SaveChangesAsync(Ct);
        });
        await Sync();
    }

    /// <summary>A code review event as the domain raises it, sent through the outbox.</summary>
    private async Task Reviewed(Guid id, Guid builtBy, bool passed)
    {
        await _host.Db(async db =>
        {
            db.OutboxMessages.Add(new OutboxMessage(_host.ProjectId, "CodeReviewed", System.Text.Json.JsonSerializer.Serialize(new
            {
                workItemId = id, projectId = _host.ProjectId, reviewedById = _senior, builtById = builtBy, passed, reason = (string?)null,
            })));
            await db.SaveChangesAsync(Ct);
        });
        await Sync();
    }

    private async Task<Guid> Submitted(string title, params ApproverRef[] approvers)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        var submitted = await _host.Send(new SubmitFeatureCommand(id, approvers));
        Assert.True(submitted.IsSuccess, submitted.ToString());
        await Sync();
        return id;
    }

    private Task<OutboxRun> Sync() => _host.Services.GetRequiredService<OutboxProcessor>().ProcessPendingAsync(Ct);
}
