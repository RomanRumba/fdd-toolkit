namespace Fdd.Core.Domain.Projects;

/// <summary>A project setting as a key and value. Every change is recorded in <see cref="SettingHistory"/>.</summary>
public sealed class Setting : Entity
{
    private Setting() { }

    public Setting(Guid projectId, string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ProjectId = projectId;
        Key = key;
        Value = value ?? "";
    }

    public Guid ProjectId { get; private set; }
    public string Key { get; private set; } = "";
    public string Value { get; private set; } = "";

    /// <summary>Changes the value and returns the audit row to save with it, or null if nothing changed.</summary>
    public SettingHistory? Change(string value, Guid changedById)
    {
        if (value == Value)
            return null;
        var history = new SettingHistory(ProjectId, Key, Value, value, changedById);
        Value = value;
        return history;
    }
}
