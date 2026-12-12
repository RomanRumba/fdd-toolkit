using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Features.Analysis.Commands.RecordFindings;

/// <summary>
/// Records the findings of a fresh-context check as comments on the work item, each with a severity and a
/// reference to its evidence. Returns the new comment ids.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record RecordFindingsCommand(Guid WorkItemId, CommentSource Source, IReadOnlyList<FindingInput> Findings)
    : ICommand<Result<IReadOnlyList<Guid>>>;
