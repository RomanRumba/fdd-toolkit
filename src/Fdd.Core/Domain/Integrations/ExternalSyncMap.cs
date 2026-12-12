namespace Fdd.Core.Domain.Integrations;

/// <summary>
/// Links a work item to its item in an external system. Sync failures are recorded here and
/// retried on the next change, without blocking the work item.
/// </summary>
public sealed class ExternalSyncMap : Entity
{
    private ExternalSyncMap() { }

    public ExternalSyncMap(Guid workItemId, Guid connectionId, string externalId, string? externalUrl = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalId);
        WorkItemId = workItemId;
        ConnectionId = connectionId;
        ExternalId = externalId;
        ExternalUrl = externalUrl;
    }

    public Guid WorkItemId { get; private set; }
    public Guid ConnectionId { get; private set; }
    public string ExternalId { get; private set; } = "";
    public string? ExternalUrl { get; private set; }

    public DateTime? LastSyncedAt { get; private set; }
    public string? LastFailure { get; private set; }
    public DateTime? LastFailureAt { get; private set; }
    public int FailureCount { get; private set; }

    /// <summary>The external item was deleted; a person decides whether to recreate it.</summary>
    public bool IsMissingExternally { get; private set; }

    /// <summary>A person decided to leave the item out of this tracker after its external item was deleted.</summary>
    public bool IsExcluded { get; private set; }

    internal void Exclude() => IsExcluded = true;

    internal void RecordSuccess(DateTime at)
    {
        LastSyncedAt = at;
        LastFailure = null;
        LastFailureAt = null;
        FailureCount = 0;
    }

    /// <summary>Recorded quietly; the next change retries. The message never contains credentials.</summary>
    internal void RecordFailure(string message, DateTime at)
    {
        LastFailure = message.Length <= 4000 ? message : message[..4000];
        LastFailureAt = at;
        FailureCount++;
    }

    internal void MarkMissing(DateTime at)
    {
        IsMissingExternally = true;
        RecordFailure("The external item no longer exists.", at);
    }
}
