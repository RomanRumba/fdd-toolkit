using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Schema.Commands.MarkApplied;

/// <summary>
/// A developer or DBA admin marks a confirmed schema change as applied, after applying it to the real database
/// themselves. The toolkit never applies changes.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper, BuiltInRoles.DbaAdmin)]
[AgentStep(SettingKeys.AgentsSchema)]
public sealed record MarkAppliedCommand(Guid SchemaChangeId) : ICommand<Result>;
