using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.Settings.Queries.GetSettings;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

[McpServerToolType]
public sealed class SettingsTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "get_settings", Title = "Get project settings", ReadOnly = true, Idempotent = true)]
    [Description("Every rule setting of this project: its value, its kind, and whether it is still the default.")]
    public async Task<CallToolResult> GetSettings(CancellationToken ct) =>
        ToolResults.Ok(await dispatcher.Query(new GetSettingsQuery(), ct));

    [McpServerTool(Name = "change_setting", Title = "Change a project setting", Idempotent = true)]
    [Description(
        "Changes one rule setting. Applies to all features, including ones already in progress, and is recorded " +
        "in the audit trail. Only admins, the CEO and project owners can change settings. Keys are listed by get_settings.")]
    public async Task<CallToolResult> ChangeSetting(
        [Description("The setting key, e.g. approvals.minimum.")] string key,
        [Description("The new value, e.g. true, 2 or 0.7.")] string value,
        CancellationToken ct)
    {
        var changed = await dispatcher.Send(new ChangeSettingCommand(key, value), ct);
        return changed.IsSuccess
            ? ToolResults.Ok(await dispatcher.Query(new GetSettingsQuery(), ct))
            : ToolResults.Fail(changed.Error);
    }

    [McpServerTool(Name = "apply_preset", Title = "Apply a settings preset", Idempotent = true)]
    [Description(
        "Fills in the rule settings from a preset: 'solo' (one person holds every role, team guardrails off), " +
        "'small-team' or 'company'. Every value can be changed later. Only admins, the CEO and project owners.")]
    public async Task<CallToolResult> ApplyPreset(
        [Description("'solo', 'small-team' or 'company'.")] string preset,
        CancellationToken ct)
    {
        var applied = await dispatcher.Send(new ApplyPresetCommand(preset), ct);
        return applied.IsSuccess
            ? ToolResults.Ok(await dispatcher.Query(new GetSettingsQuery(), ct))
            : ToolResults.Fail(applied.Error);
    }
}
