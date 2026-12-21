using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Analysis.Commands.ConfirmAnalysis;

/// <summary>
/// A developer confirms a saved analysis: its proposed schema changes and owner now count, and the feature is
/// analyzed. When the core likelihood fell between the cutoffs, they also decide whether it touches the core.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsConfirmAnalysis)]
[DecidesGate]
public sealed record ConfirmAnalysisCommand(Guid WorkItemId, bool? TouchesCoreSystem) : ICommand<Result>;
