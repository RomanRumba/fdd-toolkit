using Fdd.Core.Settings;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Bugs.Commands.SaveBugReport;

/// <summary>Saves a new version of a bug report, e.g. with evidence found later. The reporter or a developer. Returns the version.</summary>
[AgentStep(SettingKeys.AgentsBugs)]
public sealed record SaveBugReportCommand(Guid WorkItemId, string Report) : ICommand<Result<int>>;
