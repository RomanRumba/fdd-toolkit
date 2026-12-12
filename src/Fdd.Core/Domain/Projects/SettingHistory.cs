namespace Fdd.Core.Domain.Projects;

/// <summary>Audit trail: who changed a setting, when, and from what to what.</summary>
public sealed class SettingHistory : Entity
{
    private SettingHistory() { }

    public SettingHistory(Guid projectId, string key, string? oldValue, string newValue, Guid changedById)
    {
        ProjectId = projectId;
        Key = key;
        OldValue = oldValue;
        NewValue = newValue;
        ChangedById = changedById;
    }

    public Guid ProjectId { get; private set; }
    public string Key { get; private set; } = "";
    public string? OldValue { get; private set; }
    public string NewValue { get; private set; } = "";
    public Guid ChangedById { get; private set; }
}
