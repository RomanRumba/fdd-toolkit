using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.Panel.Commands.RemovePanelExpert;
using Fdd.Core.Features.Panel.Commands.SetPanelExpert;
using Fdd.Core.Features.Panel.Queries.ListPanelExperts;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class PanelTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "list_panel_experts", Title = "List the panel's experts", ReadOnly = true, Idempotent = true)]
    [Description(
        "The experts of the agent panel at each review gate (Feature, Analysis, Design, Code), the setting that names them, " +
        "and all experts of this project: the built-in ones and its own with their instructions.")]
    public async Task<CallToolResult> ListPanelExperts(CancellationToken ct = default) =>
        ToolResults.Ok(await dispatcher.Query(new ListPanelExpertsQuery(), ct));

    [McpServerTool(Name = "set_panel_expert", Title = "Add or change a panel expert", Idempotent = true)]
    [Description(
        "Adds an expert of the project's own for the agent panel, or changes its instructions. It works only at the gates " +
        "whose setting names it: change_setting with agents.experts.feature, .analysis, .design or .code. Each expert at a " +
        "gate is one more agent session. Only admins, the CEO and project owners; never an agent.")]
    public async Task<CallToolResult> SetPanelExpert(
        [Description("The name: small letters, digits and hyphens, for example 'performance'.")] string name,
        [Description("What the expert checks, which problems an agent can fix, and when a human must decide. In ASD-STE100.")] string instructions,
        CancellationToken ct = default)
    {
        var saved = await dispatcher.Send(new SetPanelExpertCommand(name, instructions), ct);
        return saved.IsSuccess ? await ListPanelExperts(ct) : ToolResults.Fail(saved.Error);
    }

    [McpServerTool(Name = "remove_panel_expert", Title = "Remove a panel expert")]
    [Description(
        "Removes an expert of the project's own. Refused while a gate's setting names it or an open panel round waits for it. " +
        "Its verdicts stay. Only admins, the CEO and project owners; never an agent.")]
    public async Task<CallToolResult> RemovePanelExpert(
        [Description("The expert's name.")] string name,
        CancellationToken ct = default)
    {
        var removed = await dispatcher.Send(new RemovePanelExpertCommand(name), ct);
        return removed.IsSuccess ? await ListPanelExperts(ct) : ToolResults.Fail(removed.Error);
    }
}
