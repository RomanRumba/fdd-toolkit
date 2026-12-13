using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Bugs.Commands.AskReporter;

/// <summary>
/// Asks the reporter of a bug a question only they can answer, while assessing or fixing it. The claim is released and
/// the bug leaves the work queue until the reporter answers; session_start shows them the question. Developers only.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsBugs)]
public sealed record AskReporterCommand(Guid WorkItemId, string Question) : ICommand<Result>;
