using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.FeatureSets.Commands.PlanFeatureSet;

/// <summary>
/// FDD's plan by feature: gives a feature set its chief programmer (a developer who leads its features through design
/// and build) and the month it should be finished by. Both are replaced; null clears them. Project owners and senior
/// developers, who make the plan in FDD.
/// </summary>
[RequiresRole(BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsPlan)]
public sealed record PlanFeatureSetCommand(Guid FeatureSetId, Guid? ChiefProgrammerId, DateOnly? PlannedFinish) : ICommand<Result>;
