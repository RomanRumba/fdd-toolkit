using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Bugs.Commands.FinishFix;

/// <summary>The fix is in: hands the bug over for testing, with what the fix changed. Developers only.</summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsBugs)]
[EndsStage]
public sealed record FinishFixCommand(Guid WorkItemId, string Summary) : ICommand<Result>;
