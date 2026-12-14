namespace Fdd.Core.Persistence.Versions;

/// <summary>
/// One row for each toolkit version that used the database, with the last migration it applied. A downgrade reads
/// it to find which migration an older version needs, and the guard reads it to name the version that made a
/// database newer than the running toolkit.
/// </summary>
public sealed class ToolkitVersionUse
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Version { get; init; }
    public required string LastMigration { get; init; }
    public DateTime UsedAt { get; init; }
}
