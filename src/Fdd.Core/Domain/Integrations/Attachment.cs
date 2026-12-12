namespace Fdd.Core.Domain.Integrations;

/// <summary>
/// A reference to a file kept outside the database, in the local folder or network share defined during setup
/// (a file-share connection). The description says what the file shows, so the record is readable without the file.
/// </summary>
public sealed class Attachment : Entity
{
    public const int DescriptionLength = 2000;

    private Attachment() { }

    /// <param name="fileName">A plain file name, already made safe for any folder.</param>
    public Attachment(Guid workItemId, Guid? connectionId, string fileName, string contentType, string description, Guid? addedById)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        WorkItemId = workItemId;
        ConnectionId = connectionId;
        FileName = fileName;
        ContentType = contentType ?? "application/octet-stream";
        // One folder per work item; the prefix keeps two files of the same name apart.
        Location = $"{WorkItems.WorkItem.RefFor(workItemId)}/{Id.ToString("N")[^8..]}-{fileName}";
        Description = description.Trim();
        AddedById = addedById;
    }

    public Guid WorkItemId { get; private set; }

    /// <summary>The file-share connection the file is stored through.</summary>
    public Guid? ConnectionId { get; private set; }

    public string FileName { get; private set; } = "";
    public string ContentType { get; private set; } = "";

    /// <summary>Path relative to the attachments folder or share, with forward slashes.</summary>
    public string Location { get; private set; } = "";

    /// <summary>What the file shows, in words: the screen, the error text, the steps it captures.</summary>
    public string Description { get; private set; } = "";

    public Guid? AddedById { get; private set; }
}
