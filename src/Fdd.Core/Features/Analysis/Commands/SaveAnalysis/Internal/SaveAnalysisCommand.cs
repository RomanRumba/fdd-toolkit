using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Analysis.Commands.SaveAnalysis;

/// <summary>
/// Saves the structured result of /analyze, replacing any earlier analysis of the feature: requirements, the classes
/// it touches and its owner, the schema changes it proposes (logged as pending), the work items it builds on,
/// difficulty, and the core system likelihood with its reasons. The narrative and diagrams go in the feature file.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsAnalyze)]
[EndsStage]
public sealed record SaveAnalysisCommand(
    Guid WorkItemId,
    IReadOnlyList<RequirementInput> Requirements,
    Guid OwnerClassId,
    IReadOnlyList<Guid> TouchedClassIds,
    IReadOnlyList<ProposedSchemaChange> SchemaChanges,
    IReadOnlyList<DependencyInput> DependsOn,
    Difficulty Difficulty,
    double CoreLikelihood,
    string CoreReasons,
    bool? TouchesCoreSystem = null) : ICommand<Result<AnalysisOutcome>>;

/// <summary>A change to the user's real database the feature needs, with its impact level.</summary>
public sealed record ProposedSchemaChange(Guid? ClassId, string Description, SchemaImpact Impact);
