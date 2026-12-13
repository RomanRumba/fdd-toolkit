using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Build.Commands.UpdateTask;

/// <summary>Records progress on one task during /build: todo, in progress, done or skipped.</summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsBuild)]
public sealed record UpdateTaskCommand(Guid WorkItemId, Guid TaskId, WorkItemTaskStatus Status) : ICommand<Result>;
