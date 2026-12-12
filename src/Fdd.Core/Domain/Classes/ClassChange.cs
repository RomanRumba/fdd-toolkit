namespace Fdd.Core.Domain.Classes;

/// <summary>A change log entry. Routine changes go here only.</summary>
public sealed class ClassChange : ClassEntry
{
    private ClassChange() { }

    public ClassChange(Guid classProfileId, Guid? workItemId, string text, EntryAuthor author)
        : base(classProfileId, workItemId, text, author)
    {
    }
}
