namespace Fdd.Core.Domain.Classes;

/// <summary>
/// Shared shape of the class knowledge tables. Entries are append-only: a change is a new row,
/// never an edit to an existing one. Each subtype is its own table.
/// </summary>
public abstract class ClassEntry : Entity
{
    protected ClassEntry() { }

    protected ClassEntry(Guid classProfileId, Guid? workItemId, string text, EntryAuthor author)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ClassProfileId = classProfileId;
        WorkItemId = workItemId;
        Text = text;
        Author = author;
    }

    public Guid ClassProfileId { get; private set; }

    /// <summary>The work item that caused the entry, when there is one.</summary>
    public Guid? WorkItemId { get; private set; }

    public string Text { get; private set; } = "";
    public EntryAuthor Author { get; private set; }

    /// <summary>Pinned entries are always loaded, regardless of age.</summary>
    public bool IsPinned { get; private set; }

    /// <summary>Only through <see cref="ClassProfile.Pin"/>, which checks the class's version.</summary>
    internal void SetPinned(bool pinned) => IsPinned = pinned;

    /// <summary>Only through a class merge: the entry now belongs to the class its class was merged into.</summary>
    internal void MoveTo(Guid classProfileId) => ClassProfileId = classProfileId;
}
