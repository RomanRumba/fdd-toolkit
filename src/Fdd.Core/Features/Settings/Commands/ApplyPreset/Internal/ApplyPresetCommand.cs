using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Settings.Commands.ApplyPreset;

/// <summary>Fills in the rule settings from a preset: solo, small-team or company. Each change is audited.</summary>
[RequiresRole(BuiltInRoles.Ceo, BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.ProjectOwner)]
[HumanOnly("agents do not change settings, people, roles or connections, so they cannot give themselves more rights.")]
public sealed record ApplyPresetCommand(string Preset) : ICommand<Result>;
