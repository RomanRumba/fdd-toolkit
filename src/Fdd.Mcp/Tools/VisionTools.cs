using System.ComponentModel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Visions;
using Fdd.Core.Features.Visions.Commands.ApproveVision;
using Fdd.Core.Features.Visions.Commands.RecordVisionCheck;
using Fdd.Core.Features.Visions.Commands.SaveVision;
using Fdd.Core.Features.Visions.Commands.StartVisionRound;
using Fdd.Core.Features.Visions.Queries.GetVision;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fdd.Mcp.Tools;

/// <summary>The end state a human wants for the app, which agents work towards with `fdd agent loop`.</summary>
[McpServerToolType]
public sealed class VisionTools(IDispatcher dispatcher)
{
    [McpServerTool(Name = "get_vision", Title = "The vision of the app", ReadOnly = true, Idempotent = true)]
    [Description(
        "The project's vision: its text, its numbered criteria with what the last check found, the features added for it, " +
        "the settings that stop agents from working on it (blockers) and the steps that wait for a human (pauses).")]
    public async Task<CallToolResult> GetVision(
        CancellationToken ct = default) =>
        ToolResults.From(await dispatcher.Query(new GetVisionQuery(), ct));

    [McpServerTool(Name = "save_vision", Title = "Write the vision")]
    [Description(
        "Writes the end state the user wants for the app, with numbered criteria that can be checked. Save after each block of " +
        "the interview, with what is not answered under '## Open questions'. It becomes a draft: " +
        "agents stop working on it until it is approved again. After an achieved vision, this starts a new one. " +
        "Humans only: stakeholders and project owners.")]
    public async Task<CallToolResult> SaveVision(
        [Description("Short title of the end state.")] string title,
        [Description("The complete vision, in Markdown: purpose, users, in scope, out of scope, limits.")] string content,
        [Description("The results that must be true at the end, in order; empty early in the interview. Each can be checked in the app. Add new ones at the end: features keep the number of their criterion.")] string[] criteria,
        [Description("The most features agents may add. Default 20.")] int? maxFeatures = null,
        CancellationToken ct = default) =>
        await Changed(await dispatcher.Send(new SaveVisionCommand(title, content, criteria, maxFeatures), ct), ct);

    [McpServerTool(Name = "approve_vision", Title = "Approve the vision")]
    [Description(
        "Only when the user says so in words. Refused while the vision has no criteria or has open questions. Lets agents add, build and complete features for the vision on their own, as " +
        "far as the agents.* settings allow. Humans only: project owners and the CEO.")]
    public async Task<CallToolResult> ApproveVision(
        CancellationToken ct = default) =>
        await Changed(await dispatcher.Send(new ApproveVisionCommand(), ct), ct);

    [McpServerTool(Name = "start_vision_round", Title = "Start a round of the vision")]
    [Description(
        "Claims the vision for one round: check the criteria, add the missing features. The runner (fdd agent loop) calls " +
        "it, then starts the session that follows the vision-work skill.")]
    public async Task<CallToolResult> StartVisionRound(
        CancellationToken ct = default) =>
        await Changed(await dispatcher.Send(new StartVisionRoundCommand(), ct), ct);

    [McpServerTool(Name = "record_vision_check", Title = "Record the check of the vision")]
    [Description(
        "Ends a round: what you found for every criterion, with evidence. When all are met and no feature of the vision is " +
        "open, the vision is achieved and the loop stops. Never mark a criterion as met that you did not see work.")]
    public async Task<CallToolResult> RecordVisionCheck(
        [Description("One for each criterion: its number, met, and evidence (what you ran and saw, or what is missing).")] CriterionResult[] results,
        CancellationToken ct = default) =>
        await Changed(await dispatcher.Send(new RecordVisionCheckCommand(results), ct), ct);

    private async Task<CallToolResult> Changed(Fdd.Core.Abstractions.Result result, CancellationToken ct) =>
        result.IsSuccess ? ToolResults.From(await dispatcher.Query(new GetVisionQuery(), ct)) : ToolResults.Fail(result.Error);
}
