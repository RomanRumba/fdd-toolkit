using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.Classes.Commands.CreateClass;
using Fdd.Core.Features.Connections.Commands.AddConnection;
using Fdd.Core.Features.Connections.Commands.RemoveConnection;
using Fdd.Core.Features.Connections.Commands.ResolveMissingExternal;
using Fdd.Core.Features.CodeSync.Commands.RecordDeliveredFeature;
using Fdd.Core.Features.Connections.Commands.SetSyncMapping;
using Fdd.Core.Features.Connections.Queries.ListConnections;
using Fdd.Core.Features.Planning.Commands.SetPriorities;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.ListSessionStart;
using Fdd.Core.Integrations;
using Fdd.Core.Outbox;
using Fdd.Core.Security;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fdd.Core.Tests.Integrations;

public sealed class ExternalSyncTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Mapping =
        """{"project":"Shop","workItemType":"User Story","fields":{"title":"System.Title","priority":"Microsoft.VSTS.Common.StackRank"},"states":{"Accepted":"New","Analyzed":"Approved"},"syncFrom":"Accepted"}""";

    private readonly FakeTracker _tracker = new();
    private CoreTestHost _host = null!;
    private Guid _owner, _author, _approver, _dev, _order, _connection;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<IEncryptionKeyProvider>(FixedKey.Random()));
            services.RemoveAll<IExternalTracker>();
            services.AddSingleton<IExternalTracker>(_tracker);
        });
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _host.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _host.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo)); // no other gates
        await _host.Send(new ChangeSettingCommand(SettingKeys.ConfirmAnalysisResults, "true")); // analyses need confirming
        _connection = (await _host.Send(new AddConnectionCommand("ado", ServiceTypes.AzureDevOps, "https://dev.azure.com/contoso",
            ConnectionAuthType.PersonalAccessToken, null, "pat-123"))).Value;
        _host.ActAs(_dev);
        _order = (await _host.Send(new CreateClassCommand("Order", null))).Value;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    // ---- Connections ----

    [Fact]
    public async Task A_connection_stores_only_encrypted_credentials_and_never_lists_them()
    {
        var stored = await _host.Db(db => db.ExternalConnections.Select(c => c.EncryptedCredentials).SingleAsync(Ct));
        Assert.StartsWith("v1:", stored);
        Assert.DoesNotContain("pat-123", stored);

        _host.ActAs(_owner);
        var listed = Assert.Single(await _host.Query(new ListConnectionsQuery()));
        Assert.True(listed.HasCredentials);
        Assert.DoesNotContain("pat-123", System.Text.Json.JsonSerializer.Serialize(listed));
    }

    [Fact]
    public async Task Only_admins_the_ceo_and_project_owners_manage_connections()
    {
        _host.ActAs(_dev);

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new AddConnectionCommand("x", ServiceTypes.Slack, "", ConnectionAuthType.None, null, null))).Error?.Kind);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new SetSyncMappingCommand(_connection, Mapping))).Error?.Kind);
    }

    [Theory]
    [InlineData("trello", "https://x.test", "token", "Unknown service type")]
    [InlineData(ServiceTypes.AzureDevOps, "http://dev.azure.com/contoso", "token", "https")]
    [InlineData(ServiceTypes.AzureDevOps, "https://dev.azure.com/contoso", "", "secret")]
    public async Task Bad_connections_are_refused(string type, string url, string secret, string message)
    {
        _host.ActAs(_owner);

        var result = await _host.Send(new AddConnectionCommand("other", type, url, ConnectionAuthType.PersonalAccessToken, null, secret));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
        Assert.Contains(message, result.Error!.Message);
    }

    [Fact]
    public async Task Mappings_are_validated_and_only_for_trackers()
    {
        _host.ActAs(_owner);
        var slack = (await _host.Send(new AddConnectionCommand("chat", ServiceTypes.Slack, "", ConnectionAuthType.None, null, null))).Value;

        Assert.Contains("title", (await _host.Send(new SetSyncMappingCommand(_connection, """{"project":"Shop","workItemType":"Bug","fields":{}}"""))).Error!.Message);
        Assert.Contains("not valid", (await _host.Send(new SetSyncMappingCommand(_connection, "{not json"))).Error!.Message);
        Assert.Contains("only issue trackers", (await _host.Send(new SetSyncMappingCommand(slack, Mapping))).Error!.Message);
        Assert.True((await _host.Send(new SetSyncMappingCommand(_connection, Mapping))).IsSuccess);
        Assert.Equal("Shop", (await _host.Query(new ListConnectionsQuery())).Single(c => c.Id == _connection).Mapping!.Project);
    }

    // ---- Sync ----

    [Fact]
    public async Task An_accepted_feature_is_created_in_the_tracker_and_follows_its_priority_and_status()
    {
        await MapIt();
        var id = await AcceptedFeature("Calculate the total of a sale");

        await Sync();
        var created = Assert.Single(_tracker.Calls);
        Assert.Equal(("create", "Calculate the total of a sale", "New"), (created.Action, created.Item.Title, created.Item.State));
        Assert.Equal("pat-123", created.Connection.Credentials!.Secret); // decrypted only inside the server

        Later();
        await Analyze(id);
        _host.ActAs(_author);
        await _host.Send(new SetPrioritiesCommand([new(id, 1)]));
        await Sync();

        var last = _tracker.Calls[^1];
        Assert.Equal(("update", created.ExternalId, 1, "Approved"), (last.Action, last.ExternalId, last.Item.Priority, last.Item.State));
        var link = await _host.Db(db => db.ExternalSyncMap.SingleAsync(Ct));
        Assert.Equal((created.ExternalId, 0), (link.ExternalId, link.FailureCount));
    }

    [Fact]
    public async Task Drafts_and_features_waiting_for_approval_stay_out_of_the_tracker()
    {
        await MapIt();
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand("Print receipts", ""))).Value;
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));

        await Sync();

        Assert.Empty(_tracker.Calls);
        Assert.Equal(0, await _host.Db(db => db.OutboxMessages.CountAsync(m => m.ProcessedAt == null, Ct)));
    }

    [Fact]
    public async Task Nothing_is_pushed_when_the_external_system_is_the_source_of_truth()
    {
        await MapIt();
        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.ExternalSyncWinner, "external"));
        await AcceptedFeature("Calculate the total of a sale");

        await Sync();

        Assert.Empty(_tracker.Calls);
    }

    [Fact]
    public async Task Without_a_mapping_nothing_syncs()
    {
        await AcceptedFeature("Calculate the total of a sale");

        await Sync();

        Assert.Empty(_tracker.Calls);
    }

    [Fact]
    public async Task A_failed_creation_is_retried_on_the_next_run_without_blocking_the_feature()
    {
        await MapIt();
        await AcceptedFeature("Calculate the total of a sale");
        _tracker.FailWith = new ExternalSyncException("Azure DevOps could not be reached.");

        var first = await Sync();
        Assert.True(first.Failed > 0);
        Assert.Equal(0, await _host.Db(db => db.ExternalSyncMap.CountAsync(Ct)));

        _tracker.FailWith = null;
        await Sync();
        Assert.Equal("create", Assert.Single(_tracker.Calls).Action);
    }

    [Fact]
    public async Task A_failing_update_is_recorded_on_the_link_and_shown_to_admins()
    {
        await MapIt();
        var id = await AcceptedFeature("Calculate the total of a sale");
        await Sync();
        Later();
        await Analyze(id);
        _tracker.FailWith = new ExternalSyncException("Azure DevOps answered 401 Unauthorized");

        await Sync();

        var link = await _host.Db(db => db.ExternalSyncMap.SingleAsync(Ct));
        Assert.True(link.FailureCount > 0);
        Assert.Contains("401", link.LastFailure);
        _host.ActAs(_owner);
        var problem = Assert.Single((await _host.Query(new ListSessionStartQuery())).ExternalSyncProblems);
        Assert.Contains("sync to ado is failing", problem.Note);
        _host.ActAs(_dev);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).ExternalSyncProblems); // not an admin
    }

    [Fact]
    public async Task A_message_is_given_up_after_five_attempts()
    {
        await MapIt();
        await AcceptedFeature("Calculate the total of a sale");
        _tracker.FailWith = new ExternalSyncException("down");

        for (var i = 0; i < OutboxProcessor.MaxAttempts; i++)
            await Sync();

        var message = await _host.Db(db => db.OutboxMessages.Where(m => m.Type == "StatusChanged").OrderBy(m => m.CreatedAt).LastAsync(Ct));
        Assert.Equal(OutboxProcessor.MaxAttempts, message.Attempts);
        Assert.NotNull(message.ProcessedAt);
        Assert.Contains("down", message.LastError);
    }

    [Fact]
    public async Task A_deleted_external_item_is_flagged_and_recreated_only_when_a_person_says_so()
    {
        await MapIt();
        var id = await AcceptedFeature("Calculate the total of a sale");
        await Sync();
        _tracker.Deleted.Add(_tracker.Calls[0].ExternalId!);

        Later();
        await Analyze(id);
        await Sync();
        var link = await _host.Db(db => db.ExternalSyncMap.SingleAsync(Ct));
        Assert.True(link.IsMissingExternally);
        Assert.Equal(0, await _host.Db(db => db.OutboxMessages.CountAsync(m => m.ProcessedAt == null, Ct))); // not retried

        _host.ActAs(_owner);
        Assert.True((await _host.Send(new ResolveMissingExternalCommand(link.Id, Recreate: true))).IsSuccess);
        await Sync();

        Assert.Equal(2, _tracker.Calls.Count(c => c.Action == "create"));
        Assert.False((await _host.Db(db => db.ExternalSyncMap.SingleAsync(Ct))).IsMissingExternally);
    }

    [Fact]
    public async Task A_deleted_external_item_can_be_left_out_for_good()
    {
        await MapIt();
        var id = await AcceptedFeature("Calculate the total of a sale");
        await Sync();
        _tracker.Deleted.Add(_tracker.Calls[0].ExternalId!);
        Later();
        await Analyze(id);
        await Sync();
        var link = await _host.Db(db => db.ExternalSyncMap.SingleAsync(Ct));

        _host.ActAs(_owner);
        await _host.Send(new ResolveMissingExternalCommand(link.Id, Recreate: false));
        _host.ActAs(_author);
        await _host.Send(new SetPrioritiesCommand([new(id, 3)]));
        await Sync();

        Assert.Single(_tracker.Calls); // only the first create
        _host.ActAs(_owner);
        Assert.Empty((await _host.Query(new ListSessionStartQuery())).ExternalSyncProblems);
    }

    [Fact]
    public async Task A_result_that_cannot_be_saved_fails_that_message_without_stopping_the_run()
    {
        await MapIt();
        _tracker.FixedId = "501"; // the tracker hands out the same id twice
        await AcceptedFeature("Calculate the total of a sale");
        Later();
        await AcceptedFeature("Print receipts");

        var run = await Sync();

        Assert.True(run.Processed > 0);
        Assert.True(run.Failed > 0);
        Assert.Equal(1, await _host.Db(db => db.ExternalSyncMap.CountAsync(Ct)));
        Assert.True(await _host.Db(db => db.OutboxMessages.AnyAsync(m => m.LastError!.Contains("Saving the result failed"), Ct)));
    }

    [Fact]
    public async Task A_connection_with_linked_items_cannot_be_removed()
    {
        await MapIt();
        await AcceptedFeature("Calculate the total of a sale");
        await Sync();

        _host.ActAs(_owner);
        var removed = await _host.Send(new RemoveConnectionCommand(_connection));

        Assert.Equal(ErrorKind.Conflict, removed.Error?.Kind);
    }

    [Fact]
    public async Task A_feature_built_outside_is_never_created_again_in_the_tracker_it_came_from()
    {
        await MapIt();
        _host.ActAs(_author);
        var draft = (await _host.Send(new CreateFeatureCommand("Print a receipt", ""))).Value;
        _host.ActAs(_owner);
        var merged = _host.Clock.Now.UtcDateTime.AddDays(-1);
        var command = new RecordDeliveredFeatureCommand("PR 42", merged, "# Receipt", "Email a receipt", "", ExternalConnectionId: _connection, ExternalId: "77");

        Assert.True((await _host.Send(command)).IsSuccess);
        Assert.True((await _host.Send(new RecordDeliveredFeatureCommand("PR 43", merged, "# Receipt", WorkItemId: draft))).IsSuccess); // known here, not linked
        await Sync();

        Assert.Empty(_tracker.Calls);
        Assert.Equal("77", (await _host.Db(db => db.ExternalSyncMap.SingleAsync(Ct))).ExternalId);
        var again = await _host.Send(command with { DeliveredIn = "PR 44", Title = "Send a receipt" });
        Assert.Contains("already linked to \"Email a receipt\"", again.Error!.Message);
    }

    // ---- Helpers ----

    private async Task MapIt()
    {
        _host.ActAs(_owner);
        Assert.True((await _host.Send(new SetSyncMappingCommand(_connection, Mapping))).IsSuccess);
    }

    /// <summary>Moves the clock on, so later changes are newer than the last push.</summary>
    private void Later() => _host.Clock.Now = _host.Clock.Now.AddMinutes(1);

    private Task<OutboxRun> Sync() => _host.Services.GetRequiredService<OutboxProcessor>().ProcessPendingAsync(Ct);

    private async Task<Guid> AcceptedFeature(string title)
    {
        _host.ActAs(_author);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SubmitFeatureCommand(id, [ApproverRef.Person(_approver)]));
        _host.ActAs(_approver);
        await _host.Send(new RecordDecisionCommand(id, ApprovalDecision.Approved, null));
        return id;
    }

    private async Task Analyze(Guid id)
    {
        _host.ActAs(_dev);
        await _host.Send(new ClaimJobCommand(id));
        await _host.Send(new SaveAnalysisCommand(id, [new RequirementInput(RequirementKind.Functional, "X.")],
            _order, [_order], [], [], Difficulty.Low, 0.1, "Reasons."));
        var confirmed = await _host.Send(new ConfirmAnalysisCommand(id, null));
        Assert.True(confirmed.IsSuccess, confirmed.ToString());
    }
}
