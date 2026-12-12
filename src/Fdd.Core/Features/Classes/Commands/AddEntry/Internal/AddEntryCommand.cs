using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Classes.Commands.AddEntry;

public enum EntryKind
{
    Decision,
    Note,
    Change,
}

/// <summary>
/// Adds a decision, note or change log entry to a class's knowledge. Entries are append-only. Write a decision or
/// note only when it is not obvious from the code, always with its reason; routine changes go in the change log.
/// Entries linked to an in-progress work item start as proposed. A pinned entry is always loaded, regardless of
/// age: pin lasting rules. Returns the entry id.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record AddEntryCommand(
    Guid ClassId,
    EntryKind Kind,
    string Text,
    string? Reason,
    Guid? WorkItemId,
    EntryAuthor Author,
    bool Pinned = false) : ICommand<Result<Guid>>;
