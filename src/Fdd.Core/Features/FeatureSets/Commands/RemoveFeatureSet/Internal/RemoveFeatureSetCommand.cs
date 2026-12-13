using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.FeatureSets.Commands.RemoveFeatureSet;

/// <summary>Removes an empty feature set. A set with features keeps them; move them out first. Project owners and senior developers.</summary>
[RequiresRole(BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsPlan)]
public sealed record RemoveFeatureSetCommand(Guid FeatureSetId) : ICommand<Result>;
