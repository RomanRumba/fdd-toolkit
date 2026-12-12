using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Settings.Commands.ApplyPreset;

/// <summary>Fills in the rule settings from a preset: solo, small-team or company. Each change is audited.</summary>
[RequiresRole(BuiltInRoles.Ceo, BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.ProjectOwner)]
public sealed record ApplyPresetCommand(string Preset) : ICommand<Result>;
