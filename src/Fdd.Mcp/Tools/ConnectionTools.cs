using System.ComponentModel;
using System.Text.Json;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.Connections.Commands.RemoveConnection;
using Fdd.Core.Features.Connections.Commands.ResolveMissingExternal;
using Fdd.Core.Features.Connections.Commands.SendTestNotification;
using Fdd.Core.Features.Connections.Commands.SetNotificationRules;
using Fdd.Core.Features.Connections.Commands.SetSyncMapping;
using Fdd.Core.Features.Connections.Queries.GetExternalItem;
using Fdd.Core.Features.Connections.Queries.ListConnections;
using Fdd.Core.Outbox;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

/// <summary>
/// Connections to external systems. There is deliberately no tool to add a connection or set its credentials:
/// that is `fdd connection add` in a terminal, so a secret never passes through the AI.
/// </summary>
[McpServerToolType]
public sealed class ConnectionTools(IDispatcher dispatcher, OutboxProcessor outbox)
{
    [McpServerTool(Name = "list_connections", Title = "List connections", ReadOnly = true, Idempotent = true)]
    [Description(
        "The project's connections to external systems (issue trackers, notification channels, file shares) with their " +
        "sync mapping, how many work items are linked, and sync problems: failures and external items that were " +
        "deleted. Credentials are never returned, only whether they are set. To add a connection or change its " +
        "credentials, the user runs `fdd connection add` in a terminal.")]
    public async Task<CallToolResult> ListConnections(CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new ListConnectionsQuery(), ct));

    [McpServerTool(Name = "set_sync_mapping", Title = "Set how work items sync to a tracker", Idempotent = true)]
    [Description(
        "Sets how work items map to an issue tracker's items, following the user's external-system skill file. The " +
        "server then pushes each feature's title, status and priority when they change; you never call the tracker " +
        "yourself. Pass an empty mapping to turn sync off. Admins, the CEO and project owners. Example mapping: " +
        "{\"project\":\"Shop\",\"workItemType\":\"User Story\",\"fields\":{\"title\":\"System.Title\"," +
        "\"priority\":\"Microsoft.VSTS.Common.StackRank\"},\"states\":{\"Accepted\":\"New\",\"Analyzed\":\"Approved\"," +
        "\"Completed\":\"Done\"},\"syncFrom\":\"Accepted\"}")]
    public async Task<CallToolResult> SetSyncMapping(
        [Description("The connection id, from list_connections.")] Guid connectionId,
        [Description("The mapping, as a JSON object; omit to turn sync off.")] JsonElement? mapping = null,
        CancellationToken ct = default)
    {
        var json = mapping is { ValueKind: JsonValueKind.Object } m ? m.GetRawText()
            : mapping is { ValueKind: JsonValueKind.String } s ? s.GetString()
            : null;
        var set = await dispatcher.Send(new SetSyncMappingCommand(connectionId, json), ct);
        return set.IsSuccess ? ToolResults.Ok(await dispatcher.Query(new ListConnectionsQuery(), ct)) : ToolResults.Fail(set.Error);
    }

    [McpServerTool(Name = "set_notification_rules", Title = "Set the project's notifications", Idempotent = true)]
    [Description(
        "Makes a channel connection (such as Slack) the project's notification channel, with the events that send a " +
        "message and their wording, following the user's notifications skill file. One channel is active per project. " +
        "Events: feature-submitted (to approvers), decision-recorded, feature-accepted (author and developers), " +
        "feature-rejected, clarification-requested, feature-analyzed (to the author), core-feature-flagged (to the people " +
        "marked for core features). Placeholders: {title} {id} {author} {by} {decision} {reason} {status} {likelihood} " +
        "{reasons}. Example: {\"messages\":{\"feature-submitted\":\"{author} asks for your approval: {title}\"}}. " +
        "Omit the rules to turn notifications off. Admins, the CEO and project owners.")]
    public async Task<CallToolResult> SetNotificationRules(
        [Description("The channel connection's id, from list_connections.")] Guid connectionId,
        [Description("The rules, as a JSON object with 'messages'; omit to turn notifications off.")] JsonElement? rules = null,
        CancellationToken ct = default)
    {
        var json = rules is { ValueKind: JsonValueKind.Object } r ? r.GetRawText()
            : rules is { ValueKind: JsonValueKind.String } s ? s.GetString()
            : null;
        var set = await dispatcher.Send(new SetNotificationRulesCommand(connectionId, json), ct);
        return set.IsSuccess ? ToolResults.Ok(await dispatcher.Query(new ListConnectionsQuery(), ct)) : ToolResults.Fail(set.Error);
    }

    [McpServerTool(Name = "send_test_notification", Title = "Send yourself a test notification")]
    [Description("Sends a test message to you through the project's notification channel, to check the channel and your address.")]
    public async Task<CallToolResult> SendTestNotification(CancellationToken ct = default)
    {
        var sent = await dispatcher.Send(new SendTestNotificationCommand(), ct);
        return sent.IsSuccess ? ToolResults.Ok(new { result = sent.Value }) : ToolResults.Fail(sent.Error);
    }

    [McpServerTool(Name = "get_external_item", Title = "Read an item from a tracker", ReadOnly = true, Idempotent = true)]
    [Description(
        "Reads one item from a connected issue tracker (for example an Azure DevOps work item, a GitHub issue named owner/repo#123, a Jira issue such as SHOP-123, or a support ticket a bug " +
        "starts from) through the server, as plain text: title, description, repro steps, state and link. You never call " +
        "the tracker yourself.")]
    public async Task<CallToolResult> GetExternalItem(
        [Description("The tracker connection's id, from list_connections.")] Guid connectionId,
        [Description("The item's id in the tracker.")] string externalId,
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetExternalItemQuery(connectionId, externalId), ct));

    [McpServerTool(Name = "remove_connection", Title = "Remove a connection", Destructive = true)]
    [Description("Removes a connection and its stored credentials. Refused while work items are linked through it. Admins, the CEO and project owners.")]
    public async Task<CallToolResult> RemoveConnection(
        [Description("The connection id.")] Guid connectionId,
        CancellationToken ct = default)
    {
        var removed = await dispatcher.Send(new RemoveConnectionCommand(connectionId), ct);
        return removed.IsSuccess ? ToolResults.Ok(new { connectionId, removed = true }) : ToolResults.Fail(removed.Error);
    }

    [McpServerTool(Name = "resolve_missing_external", Title = "Decide about a deleted external item")]
    [Description(
        "For a work item whose item in the tracker was deleted: recreate it there on the next sync, or leave it out of " +
        "that tracker from now on. Only with the user's decision. Admins, the CEO and project owners.")]
    public async Task<CallToolResult> ResolveMissingExternal(
        [Description("The link id (mapId), from list_connections problems.")] Guid linkId,
        [Description("True to recreate the external item, false to leave it out.")] bool recreate,
        CancellationToken ct = default)
    {
        var resolved = await dispatcher.Send(new ResolveMissingExternalCommand(linkId, recreate), ct);
        return resolved.IsSuccess ? ToolResults.Ok(new { linkId, recreate }) : ToolResults.Fail(resolved.Error);
    }

    [McpServerTool(Name = "sync_now", Title = "Sync with external systems now")]
    [Description(
        "Sends pending changes to connected external systems now instead of waiting for the next automatic run. " +
        "Failures are recorded and retried; nothing blocks the work items. Returns what was sent and what failed.")]
    public async Task<CallToolResult> SyncNow(CancellationToken ct = default)
    {
        var run = await outbox.ProcessPendingAsync(ct);
        return ToolResults.Ok(new
        {
            run.Processed,
            run.Failed,
            run.GaveUp,
            run.Remaining,
            problems = (await dispatcher.Query(new ListConnectionsQuery(), ct)).SelectMany(c => c.Problems),
        });
    }
}
