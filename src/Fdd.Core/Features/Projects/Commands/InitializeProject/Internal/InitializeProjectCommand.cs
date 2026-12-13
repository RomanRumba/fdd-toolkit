using Fdd.Core.Settings;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Projects.Commands.InitializeProject;

/// <summary>
/// First-time setup, run by `fdd init`: creates the project, the person running init with their roles,
/// and the settings from a preset. It needs no role because nobody holds one yet, so it is offered only
/// by the CLI and never as an MCP tool.
/// </summary>
[HumanOnly("agents do not change settings, people, roles or connections, so they cannot give themselves more rights.")]
public sealed record InitializeProjectCommand(
    string ProjectName,
    string PersonName,
    string Email,
    IReadOnlyList<string> Roles,
    string Preset) : ICommand<Result<InitializedProject>>;

public sealed record InitializedProject(Guid ProjectId, Guid PersonId);
