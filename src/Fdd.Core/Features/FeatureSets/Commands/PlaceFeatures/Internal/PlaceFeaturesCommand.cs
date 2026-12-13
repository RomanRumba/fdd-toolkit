using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.FeatureSets.Commands.PlaceFeatures;

/// <summary>
/// Puts features in a feature set, or takes them out of any set with a null set. All of them or none. Completed,
/// rejected and cancelled features keep their set. Project owners and senior developers.
/// </summary>
[RequiresRole(BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsPlan)]
public sealed record PlaceFeaturesCommand(Guid? FeatureSetId, IReadOnlyList<Guid> WorkItemIds) : ICommand<Result>;
