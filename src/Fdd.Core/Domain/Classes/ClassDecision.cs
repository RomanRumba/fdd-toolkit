namespace Fdd.Core.Domain.Classes;

/// <summary>A decision about the class, with its reason. Only written when not obvious from the code.</summary>
public sealed class ClassDecision : ClassEntry
{
    private ClassDecision() { }

    public ClassDecision(Guid classProfileId, Guid? workItemId, string text, string reason, EntryAuthor author)
        : base(classProfileId, workItemId, text, author)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Reason = reason;
        Status = workItemId is null ? EntryStatus.Active : EntryStatus.Proposed;
    }

    public string Reason { get; private set; } = "";

    /// <summary>Proposed while its work item is in progress, active once it completes.</summary>
    public EntryStatus Status { get; private set; }

    /// <summary>The decision that replaced this one, so agents load the current one.</summary>
    public Guid? SupersededById { get; private set; }

    /// <summary>
    /// Replaced by a later decision. Agents never settle a conflict between themselves: a developer decides,
    /// and the replacement points back here.
    /// </summary>
    internal Abstractions.Result SupersedeWith(ClassDecision replacement)
    {
        if (Status is EntryStatus.Superseded or EntryStatus.Discarded)
            return Abstractions.Error.Conflict($"This decision is already {Status.ToString().ToLowerInvariant()}.");
        if (replacement.ClassProfileId != ClassProfileId)
            return Abstractions.Error.Invalid("A decision is superseded by a decision on the same class.");
        Status = EntryStatus.Superseded;
        SupersededById = replacement.Id;
        return Abstractions.Result.Ok();
    }

    /// <summary>Its work item was completed: the decision now holds.</summary>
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
