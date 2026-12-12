namespace Fdd.Core.Domain.Schema;

public enum SchemaImpact
{
    /// <summary>No schema changes.</summary>
    None,
    /// <summary>Simple changes that can be done during production hours.</summary>
    Small,
    /// <summary>Changes that could cause production hiccups.</summary>
    Medium,
    /// <summary>Changes that must be done off hours.</summary>
    Large,
}

public enum SchemaChangeStatus
{
    Pending,
    Confirmed,
    Applied,
    /// <summary>The work item was cancelled, rejected or closed before the change was applied.</summary>
    Discarded,
}

/// <summary>
/// A proposed change to the user's real database. Logged as pending, then confirmed, then applied.
/// The toolkit never applies it; a developer or DBA admin marks it applied.
/// </summary>
public sealed class SchemaChange : Entity
{
    private SchemaChange() { }

    public SchemaChange(Guid projectId, Guid workItemId, Guid? classProfileId, string description, SchemaImpact impact)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ProjectId = projectId;
        WorkItemId = workItemId;
        ClassProfileId = classProfileId;
        Description = description;
        Impact = impact;
    }

    public Guid ProjectId { get; private set; }
    public Guid WorkItemId { get; private set; }
    public Guid? ClassProfileId { get; private set; }
    public string Description { get; private set; } = "";
    public SchemaImpact Impact { get; private set; }
    public SchemaChangeStatus Status { get; private set; } = SchemaChangeStatus.Pending;

    /// <summary>The migration script /build prepared, when there is one.</summary>
    public string? MigrationScript { get; private set; }

    public Guid? ConfirmedById { get; private set; }
    public DateTime? ConfirmedAt { get; private set; }
    public Guid? AppliedById { get; private set; }
    public DateTime? AppliedAt { get; private set; }

    /// <summary>A developer confirmed the proposed change (or the project does not require confirmation).</summary>
    internal void Confirm(Guid by, DateTime at)
    {
        if (Status != SchemaChangeStatus.Pending)
            return;
        Status = SchemaChangeStatus.Confirmed;
        ConfirmedById = by;
        ConfirmedAt = at;
    }

    /// <summary>
    /// A developer or DBA admin applied the change to the real database; the toolkit never does. When the project
    /// requires DBA sign-off on large changes, only a DBA admin can mark a large change applied.
    /// </summary>
    public Abstractions.Result MarkApplied(Guid by, bool byDbaAdmin, bool dbaSignOffRequired, DateTime at)
    {
        if (Status != SchemaChangeStatus.Confirmed)
            return Abstractions.Error.Conflict($"Only a confirmed change can be marked applied; this one is {Status}.");
        if (Impact == SchemaImpact.Large && dbaSignOffRequired && !byDbaAdmin)
            return Abstractions.Error.Denied("This is a large (off-hours) change and the project requires DBA sign-off: a DBA admin marks it applied.");
        Status = SchemaChangeStatus.Applied;
        AppliedById = by;
        AppliedAt = at;
        return Abstractions.Result.Ok();
    }

    /// <summary>
    /// Its feature changed after the analysis (the analysis is stale): the change is proposed again, not confirmed, so
    /// no other analysis builds on it until the feature is analyzed again. A change already applied stays applied.
    /// </summary>
    internal void ReturnToPending()
    {
        if (Status != SchemaChangeStatus.Confirmed)
            return;
        Status = SchemaChangeStatus.Pending;
        ConfirmedById = null;
        ConfirmedAt = null;
    }

    /// <summary>Its work item was dropped before the change reached the real database.</summary>
    internal void Discard()
    {
        if (Status is SchemaChangeStatus.Pending or SchemaChangeStatus.Confirmed)
            Status = SchemaChangeStatus.Discarded;
    }
}
