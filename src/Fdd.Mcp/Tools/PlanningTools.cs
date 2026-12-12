using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.Planning.Commands.SetPriorities;
using Fdd.Core.Features.Planning.Queries.ListTodo;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

public sealed record PriorityArg(
    [property: Description("The feature.")] Guid WorkItemId,
    [property: Description("1 comes first. Null to remove its priority.")] int? Priority);

[McpServerToolType]
public sealed class PlanningTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "list_todo", Title = "Features ready to plan", ReadOnly = true, Idempotent = true)]
    [Description(
        "The analyzed features ready to prioritize, in priority order (unprioritized last), each with its estimate: " +
        "difficulty, schema impact, owner class, core flag, open findings on the analysis, and the features it builds " +
        "on. Also lists features waiting for a core sign-off or for their analysis to be confirmed, and how many are " +
        "not analyzed yet.")]
    public async Task<CallToolResult> ListTodo(CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new ListTodoQuery(), ct));

    [McpServerTool(Name = "set_priorities", Title = "Prioritize features", Idempotent = true)]
    [Description(
        "Sets the priority of one or more ready features (1 comes first), all together or none. Only what the " +
        "stakeholder decided. Stakeholders, project owners and the CEO. Returns the updated list.")]
    public async Task<CallToolResult> SetPriorities(
        [Description("Each feature and its new priority.")] PriorityArg[] priorities,
        CancellationToken ct = default)
    {
        var set = await dispatcher.Send(new SetPrioritiesCommand(
            (priorities ?? []).Select(p => new PriorityInput(p.WorkItemId, p.Priority)).ToList()), ct);
        return set.IsSuccess ? ToolResults.Ok(await dispatcher.Query(new ListTodoQuery(), ct)) : ToolResults.Fail(set.Error);
    }
}
