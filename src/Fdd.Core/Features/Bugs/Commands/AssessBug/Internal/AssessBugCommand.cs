using Fdd.Core.Settings;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Analysis.Commands.SaveAnalysis;

namespace Fdd.Core.Features.Bugs.Commands.AssessBug;

/// <summary>
/// Records the assessment of a claimed bug: the cause, the confirmed severity, the classes involved and their owner,
/// any schema changes the fix needs, and the core likelihood with reasons. Moves the bug to fixing. Developers only.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
[AgentStep(SettingKeys.AgentsBugs)]
[EndsStage]
public sealed record AssessBugCommand(
    Guid WorkItemId,
    string Cause,
    Severity Severity,
    Guid? OwnerClassId,
    IReadOnlyList<Guid> TouchedClassIds,
    IReadOnlyList<ProposedSchemaChange> SchemaChanges,
    double CoreLikelihood,
    string CoreReasons) : ICommand<Result<CoreOutcome>>;
