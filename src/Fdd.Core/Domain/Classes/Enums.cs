namespace Fdd.Core.Domain.Classes;

public enum ClassOrigin
{
    /// <summary>A class from the domain model diagram (docs/domain-model.md), added by import_domain_model.</summary>
    FromDiagram,
    /// <summary>Created by hand for code with no table, such as a UI component or a service.</summary>
    Manual,
}

public enum EntryStatus
{
    /// <summary>Written while its work item is in progress.</summary>
    Proposed,
    /// <summary>Its work item completed.</summary>
    Active,
    /// <summary>Replaced by a later decision.</summary>
    Superseded,
    /// <summary>Its work item was dropped, rejected or closed without being built.</summary>
    Discarded,
}

public enum EntryAuthor
{
    OwnerAgent,
    AnalyzeAgent,
    Developer,
}

/// <summary>Relationship kinds from Mermaid class diagrams.</summary>
public enum RelationshipKind
{
    Association,
    Inheritance,
    Composition,
    Aggregation,
    Dependency,
    Realization,
}
