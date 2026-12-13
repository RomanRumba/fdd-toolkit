using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Analysis.Commands.SetCoreFlag;

/// <summary>
/// A developer sets or clears the touches-core-system flag, overriding the assessment. The score and reasons are
/// kept and the change is recorded as a comment, so the call can be audited.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsConfirmAnalysis)]
public sealed record SetCoreFlagCommand(Guid WorkItemId, bool TouchesCoreSystem, string Reason) : ICommand<Result>;
