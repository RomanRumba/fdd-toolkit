namespace Fdd.Core.Domain;

/// <summary>
/// Base for every table. Ids are version 7 GUIDs, so they sort by creation time.
/// Timestamps are UTC and are set by the DbContext on save.
/// </summary>
public abstract class Entity
{
    public Guid Id { get; protected init; } = Guid.CreateVersion7();

    public DateTime CreatedAt { get; internal set; }

    public DateTime UpdatedAt { get; internal set; }
}
