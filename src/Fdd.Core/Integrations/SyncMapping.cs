using System.Text.Json;
using System.Text.Json.Serialization;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Integrations;

/// <summary>
/// How a work item becomes an item in an issue tracker: which project and item type, which fields receive the
/// title, priority and description, how statuses translate, and from which status on the item exists there.
/// Written by the agent from the user's external-system skill file, stored on the connection, and followed by the
/// server; the agent never calls the external system itself.
/// </summary>
public sealed record SyncMapping(
    string Project,
    string WorkItemType,
    SyncFields Fields,
    IReadOnlyDictionary<WorkItemStatus, string>? States = null,
    WorkItemStatus SyncFrom = WorkItemStatus.Accepted)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
    };

    /// <summary>Statuses from <see cref="SyncFrom"/> on, in the order a feature moves through them.</summary>
    private static readonly WorkItemStatus[] FeatureFlow =
    [
        WorkItemStatus.Draft, WorkItemStatus.WaitingForApproval, WorkItemStatus.Accepted, WorkItemStatus.NeedsClarification,
        WorkItemStatus.Analyzed, WorkItemStatus.InDesign, WorkItemStatus.InBuild, WorkItemStatus.InReview, WorkItemStatus.Completed,
    ];

    /// <summary>Whether an item in this status should exist in the tracker (it is created there when it first does).</summary>
    public bool Covers(WorkItemStatus status)
    {
        var from = Array.IndexOf(FeatureFlow, SyncFrom);
        var at = Array.IndexOf(FeatureFlow, status);
        return from >= 0 && at >= from;
    }

    public static (SyncMapping? Mapping, string? Problem) Parse(string json)
    {
        try
        {
            var mapping = JsonSerializer.Deserialize<SyncMapping>(json, Json);
            return mapping is null ? (null, "The mapping is empty.") : (mapping, mapping.Problem());
        }
        catch (JsonException e)
        {
            return (null, $"The mapping is not valid: {e.Message}");
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    private string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Project))
            return "The mapping needs the external project.";
        if (string.IsNullOrWhiteSpace(WorkItemType))
            return "The mapping needs the external work item type, e.g. 'User Story'.";
        if (Fields is null || string.IsNullOrWhiteSpace(Fields.Title))
            return "The mapping needs the field that receives the title, e.g. 'System.Title'.";
        if (!FeatureFlow.Contains(SyncFrom))
            return $"syncFrom must be a feature status, e.g. Accepted.";
        return null;
    }
}

/// <summary>External field names. Only Title is required; a field left out is not synced.</summary>
public sealed record SyncFields(string Title, string? Priority = null, string? Description = null);
