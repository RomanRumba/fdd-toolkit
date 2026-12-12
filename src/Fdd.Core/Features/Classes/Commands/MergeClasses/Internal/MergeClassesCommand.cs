using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Classes.Commands.MergeClasses;

/// <summary>
/// Merges one class into another, when a table was renamed (the import reports the old name as missing from the
/// diagram) or two classes turn out to be one. The knowledge of the first class (its decisions, notes and change log)
/// moves to the second, with a change entry that records the merge and why, and work items that touch or are owned
/// by the first class point to the second. The first class is kept for history but no longer listed.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record MergeClassesCommand(Guid FromClassId, Guid IntoClassId, string Reason) : ICommand<Result<MergedClasses>>;

/// <summary>What the merge moved.</summary>
public sealed record MergedClasses(string From, string Into, int EntriesMoved, int WorkItemsUpdated);
