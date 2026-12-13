using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.FeatureSets.Commands.CreateFeatureSet;

/// <summary>
/// Creates an FDD feature set: a business activity that groups features, named like "Selling a product", optionally
/// in a subject area such as "Sales". Project owners and senior developers, who build the features list in FDD.
/// Returns the set's id.
/// </summary>
[RequiresRole(BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsPlan)]
public sealed record CreateFeatureSetCommand(string Name, string? SubjectArea) : ICommand<Result<Guid>>;
