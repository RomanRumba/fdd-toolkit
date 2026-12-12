using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Classes;

namespace Fdd.Core.Features.Classes.Queries.GetModelSlice;

/// <summary>
/// The part of the domain model around some classes: those classes plus their neighbours one or two relationships
/// away, with members and relationships, and the same slice as Mermaid. Only this part needs to be loaded.
/// </summary>
public sealed record GetModelSliceQuery(IReadOnlyList<string> ClassNames, int Hops = 1) : IQuery<ModelSlice>;

public sealed record ModelSlice(
    IReadOnlyList<SliceClass> Classes,
    IReadOnlyList<SliceRelationship> Relationships,
    string Mermaid,
    IReadOnlyList<string> UnknownNames);

public sealed record SliceClass(Guid Id, string Name, ClassOrigin Origin, int Distance, IReadOnlyList<string> Members);

public sealed record SliceRelationship(
    string From, string To, RelationshipKind Kind, string? Label, string? FromMultiplicity = null, string? ToMultiplicity = null);
