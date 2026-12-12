using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.Classes.Commands.ImportDomainModel;

/// <summary>
/// Reads the Mermaid class diagram from docs/domain-model.md into class profiles and their relationships, so
/// only the affected part of the model is ever loaded. Classes are matched by name: new ones are added, existing
/// ones get their members refreshed and keep all their knowledge. A class that disappeared from the diagram is
/// reported (with their ids, for merge_classes or retire_class), never deleted. A retired class that is in the
/// diagram again is revived. Relationships, with their multiplicities, are replaced by the diagram's.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper, BuiltInRoles.DbaAdmin)]
public sealed record ImportDomainModelCommand(string Mermaid) : ICommand<Result<ImportReport>>;

public sealed record ImportReport(
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Updated,
    int Unchanged,
    IReadOnlyList<ImportedClass> MissingFromDiagram,
    int Relationships,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<ImportedClass> Classes);

/// <summary>A class in the diagram, with the id and the version that the next writes need (such as update_class_summary).</summary>
public sealed record ImportedClass(string Name, Guid Id, long Version);
