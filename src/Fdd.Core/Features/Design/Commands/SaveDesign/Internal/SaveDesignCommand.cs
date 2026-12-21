using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;

namespace Fdd.Core.Features.Design.Commands.SaveDesign;

/// <summary>
/// /design: saves the developer's technical approach and the ordered task list for /build, replacing any earlier
/// design. When SchemaChanges is given, it replaces the feature's unapplied schema changes (the design refines what
/// the analysis proposed); when null, the analysis's changes stay. The design section itself goes in the feature file.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsDesign)]
[EndsStage]
public sealed record SaveDesignCommand(
    Guid WorkItemId,
    string Approach,
    IReadOnlyList<string> Tasks,
    IReadOnlyList<ProposedSchemaChange>? SchemaChanges) : ICommand<Result<DesignOutcome>>;
