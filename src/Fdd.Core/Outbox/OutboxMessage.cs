using Fdd.Core.Domain;

namespace Fdd.Core.Outbox;

/// <summary>
/// A domain event waiting to be handled (notification, external sync). Written in the same transaction
/// as the change that raised it, so nothing is lost if the process stops. Processed by the worker in
/// remote mode, and at session start and end in local mode.
/// </summary>
public sealed class OutboxMessage : Entity
{
    private OutboxMessage() { }

    public OutboxMessage(Guid? projectId, string type, string payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ProjectId = projectId;
        Type = type;
        Payload = payload;
    }

    public Guid? ProjectId { get; private set; }

    /// <summary>The event's type name, used to pick a handler.</summary>
    public string Type { get; private set; } = "";

    /// <summary>The event as JSON.</summary>
    public string Payload { get; private set; } = "";

    public DateTime? ProcessedAt { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    internal void MarkProcessed(DateTime at) => ProcessedAt = at;

    /// <summary>Records a failed attempt. After <paramref name="maxAttempts"/> the message is given up (processed, error kept).</summary>
    internal bool RecordFailure(string error, DateTime at, int maxAttempts)
    {
        Attempts++;
        LastError = error.Length <= 4000 ? error : error[..4000];
        if (Attempts < maxAttempts)
            return false;
        ProcessedAt = at;
        return true;
    }
}
