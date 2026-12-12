using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Settings.Commands.ChangeSetting;

/// <summary>Changes one project setting. The change is recorded in the audit trail.</summary>
[RequiresRole(BuiltInRoles.Ceo, BuiltInRoles.Sysadmin, BuiltInRoles.DbaAdmin, BuiltInRoles.ProjectOwner)]
public sealed record ChangeSettingCommand(string Key, string Value) : ICommand<Result>;
