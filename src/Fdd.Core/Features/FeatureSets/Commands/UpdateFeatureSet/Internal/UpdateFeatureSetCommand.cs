using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.FeatureSets.Commands.UpdateFeatureSet;

/// <summary>
/// Renames a feature set or moves it to another subject area. Null leaves a field as it is; an empty subject area
/// takes the set out of its area. Project owners and senior developers.
/// </summary>
[RequiresRole(BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsPlan)]
public sealed record UpdateFeatureSetCommand(Guid FeatureSetId, string? Name, string? SubjectArea) : ICommand<Result>;
