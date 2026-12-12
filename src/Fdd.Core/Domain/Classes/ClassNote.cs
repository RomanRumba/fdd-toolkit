namespace Fdd.Core.Domain.Classes;

/// <summary>An important implementation note for the class.</summary>
public sealed class ClassNote : ClassEntry
{
    private ClassNote() { }

    public ClassNote(Guid classProfileId, Guid? workItemId, string text, string? reason, EntryAuthor author)
        : base(classProfileId, workItemId, text, author)
    {
        Reason = reason;
        Status = workItemId is null ? EntryStatus.Active : EntryStatus.Proposed;
    }

    public string? Reason { get; private set; }

    /// <summary>Proposed while its work item is in progress, active once it completes.</summary>
    public EntryStatus Status { get; private set; }

    /// <summary>Its work item was completed: the note now holds.</summary>
    internal void Activate()
    {
        if (Status == EntryStatus.Proposed)
            Status = EntryStatus.Active;
    }

    /// <summary>Its work item was dropped before being built.</summary>
    internal void Discard()
    {
        if (Status == EntryStatus.Proposed)
            Status = EntryStatus.Discarded;
    }
}
