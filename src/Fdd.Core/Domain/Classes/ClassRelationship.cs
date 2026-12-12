namespace Fdd.Core.Domain.Classes;

/// <summary>A relationship between two classes, created from the imported Mermaid.</summary>
public sealed class ClassRelationship : Entity
{
    private ClassRelationship() { }

    public ClassRelationship(Guid projectId, Guid fromClassId, Guid toClassId, RelationshipKind kind, string? label = null,
        string? fromMultiplicity = null, string? toMultiplicity = null)
    {
        FromMultiplicity = fromMultiplicity;
        ToMultiplicity = toMultiplicity;
        ProjectId = projectId;
        FromClassId = fromClassId;
        ToClassId = toClassId;
        Kind = kind;
        Label = label;
    }

    public Guid ProjectId { get; private set; }
    public Guid FromClassId { get; private set; }
    public Guid ToClassId { get; private set; }
    public RelationshipKind Kind { get; private set; }
    public string? Label { get; private set; }

    /// <summary>How many of the "from" class take part, as written in the diagram, e.g. "*" or "0..1".</summary>
    public string? FromMultiplicity { get; private set; }

    /// <summary>How many of the "to" class take part, e.g. "1".</summary>
    public string? ToMultiplicity { get; private set; }
}
