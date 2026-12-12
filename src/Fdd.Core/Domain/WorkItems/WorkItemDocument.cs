using System.Security.Cryptography;
using System.Text;

namespace Fdd.Core.Domain.WorkItems;

/// <summary>
/// One saved version of a work item's document: drafts before acceptance, versions saved back
/// during clarification or update, and the final content once the feature file is archived.
/// </summary>
public sealed class WorkItemDocument : Entity, IWorkItemPart
{
    private WorkItemDocument() { }

    internal WorkItemDocument(Guid workItemId, int version, string content, string contentHash, Guid? savedById)
    {
        WorkItemId = workItemId;
        Version = version;
        Content = content;
        ContentHash = contentHash;
        SavedById = savedById;
    }

    public Guid WorkItemId { get; private set; }
    public int Version { get; private set; }
    public string Content { get; private set; } = "";
    public string ContentHash { get; private set; } = "";
    public Guid? SavedById { get; private set; }

    /// <summary>The version stakeholders approved, kept so later changes can be compared to it.</summary>
    public bool IsApprovedVersion { get; private set; }

    /// <summary>The archived content of a completed feature.</summary>
    public bool IsFinal { get; private set; }

    internal void MarkApproved() => IsApprovedVersion = true;

    internal void MarkFinal() => IsFinal = true;

    public static string Hash(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
}
