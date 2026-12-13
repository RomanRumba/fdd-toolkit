using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.WorkItems.Commands.CreateFeature;

/// <summary>
/// /new-feature: a stakeholder's short, high-level description becomes a draft feature. RelatedFeatureId links it to an
/// earlier feature, e.g. when a completed feature is reopened: the archived one is never revived, a new one is linked
/// to it. Returns the new work item's id.
/// Senior developers may create features too: in FDD the chief programmers derive the features list from the overall
/// model (/features-list). Such a feature is a draft like any other, and the stakeholders still approve it.
/// </summary>
[RequiresRole(BuiltInRoles.Stakeholder, BuiltInRoles.ProjectOwner, BuiltInRoles.SeniorDeveloper)]
[HumanOnly("agents never add new features.")]
public sealed record CreateFeatureCommand(string Title, string Description, Guid? RelatedFeatureId = null) : ICommand<Result<Guid>>;
