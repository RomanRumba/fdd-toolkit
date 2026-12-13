using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Build.Commands.AddTask;

/// <summary>Adds a task found during /build, after the others. Returns the task id.</summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsBuild)]
public sealed record AddTaskCommand(Guid WorkItemId, string Title) : ICommand<Result<Guid>>;
