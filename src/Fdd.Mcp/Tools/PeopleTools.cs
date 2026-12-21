using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.People.Commands.AddPerson;
using Fdd.Core.Features.People.Commands.AssignRole;
using Fdd.Core.Features.People.Commands.RemoveRole;
using Fdd.Core.Features.People.Commands.UpdatePerson;
using Fdd.Core.Features.People.Queries.GetAgentActivity;
using Fdd.Core.Features.People.Queries.ListPeople;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class PeopleTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "list_people", Title = "List people and roles", ReadOnly = true, Idempotent = true)]
    [Description(
        "The people in this project with their roles, and every role with its id. " +
        "The person you act as is marked isYou. Use the ids to name approvers.")]
    public async Task<CallToolResult> ListPeople(CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new ListPeopleQuery(), ct));

    [McpServerTool(Name = "agent_activity", Title = "What the AI agents do", ReadOnly = true, Idempotent = true)]
    [Description(
        "The project's AI agents: what each works on now (its claims), the status changes it made in the last days, " +
        "the features agents built that wait for a human to confirm completion, and the builds agents failed too often, " +
        "which a human takes over. Empty when the project has no agents.")]
    public async Task<CallToolResult> AgentActivity(
        [Description("How many days back to list each agent's steps, 1 to 90. Default 7.")] int days = 7,
        CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new GetAgentActivityQuery(days), ct));

    [McpServerTool(Name = "add_person", Title = "Add a person to the project")]
    [Description(
        "Adds a person with their roles: stakeholder, ceo, developer, senior-developer, sysadmin, dba-admin, " +
        "project-owner. Optionally their notification address in this project (for Slack, their member id). On a team " +
        "server, someone whose email is already known (from another project) is linked with the name they have. " +
        "Admins, the CEO and project owners. Set agent for an AI agent that works on its own: the " +
        "agents.* settings say which steps it may do (adding features and confirming completion are off by default). Returns the updated list of people.")]
    public async Task<CallToolResult> AddPerson(
        [Description("Their name.")] string name,
        [Description("Their email. An agent needs one of its own, such as builder-1@agents.local.")] string email,
        [Description("Their roles in this project.")] string[] roles,
        [Description("Their address on the notification channel, e.g. a Slack member id like U012AB3CD.")] string? notificationAddress = null,
        [Description("True for an AI agent that works on its own.")] bool agent = false,
        CancellationToken ct = default)
    {
        var added = await dispatcher.Send(new AddPersonCommand(name, email, roles ?? [], notificationAddress, agent), ct);
        return added.IsSuccess ? ToolResults.Ok(await dispatcher.Query(new ListPeopleQuery(), ct)) : ToolResults.Fail(added.Error);
    }

    [McpServerTool(Name = "update_person", Title = "Update a person's details", Idempotent = true)]
    [Description(
        "Changes a person's name, email, notification address, or whether they hear about features that touch the core " +
        "system. Leave out what does not change; an empty address removes it. Everyone can change their own details; " +
        "someone else's needs an admin, the CEO or a project owner. The address and the core flag are for this project " +
        "only. Name and email are shared with the person's other projects on the server, so for someone also in " +
        "another project only they change those.")]
    public async Task<CallToolResult> UpdatePerson(
        [Description("The person's id, from list_people.")] Guid personId,
        [Description("New name.")] string? name = null,
        [Description("New email.")] string? email = null,
        [Description("New notification address; empty to remove it.")] string? notificationAddress = null,
        [Description("Whether they are told about features that touch the core system.")] bool? notifyOnCoreFeatures = null,
        CancellationToken ct = default)
    {
        var updated = await dispatcher.Send(new UpdatePersonCommand(personId, name, email, notificationAddress, notifyOnCoreFeatures), ct);
        return updated.IsSuccess ? ToolResults.Ok(await dispatcher.Query(new ListPeopleQuery(), ct)) : ToolResults.Fail(updated.Error);
    }

    [McpServerTool(Name = "assign_role", Title = "Give a person a role", Idempotent = true)]
    [Description("Gives a person in the project another role. Admins, the CEO and project owners.")]
    public async Task<CallToolResult> AssignRole(
        [Description("The person's id.")] Guid personId,
        [Description("The role's name, e.g. senior-developer.")] string role,
        CancellationToken ct = default)
    {
        var assigned = await dispatcher.Send(new AssignRoleCommand(personId, role), ct);
        return assigned.IsSuccess ? ToolResults.Ok(await dispatcher.Query(new ListPeopleQuery(), ct)) : ToolResults.Fail(assigned.Error);
    }

    [McpServerTool(Name = "remove_role", Title = "Take a role from a person")]
    [Description(
        "Takes a role from a person. A person keeps at least one role, and someone in the project always keeps the " +
        "ability to manage people, roles and settings. Admins, the CEO and project owners.")]
    public async Task<CallToolResult> RemoveRole(
        [Description("The person's id.")] Guid personId,
        [Description("The role's name.")] string role,
        CancellationToken ct = default)
    {
        var removed = await dispatcher.Send(new RemoveRoleCommand(personId, role), ct);
        return removed.IsSuccess ? ToolResults.Ok(await dispatcher.Query(new ListPeopleQuery(), ct)) : ToolResults.Fail(removed.Error);
    }
}
