namespace Fdd.Core.Abstractions;

/// <summary>
/// An agent (a person of kind agent) may send this command only when the project's agent setting
/// <see cref="SettingKey"/> is on. Humans are not affected. A command without this attribute or
/// <see cref="HumanOnlyAttribute"/> is open to agents that hold the role.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class AgentStepAttribute(string settingKey) : Attribute
{
    public string SettingKey { get; } = settingKey;
}

/// <summary>Only a human may send this command; an agent is always refused. The reason says why.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class HumanOnlyAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}

/// <summary>
/// The command decides a review gate. An agent never decides one alone: three fresh agents decide it as a panel
/// (record_panel_verdict). Humans are not affected.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class DecidesGateAttribute : Attribute;

/// <summary>
/// The command ends a stage of the work item named by the command's <c>WorkItemId</c>. An agent must first record a
/// hand-off for the next stage (record_handoff), which starts with a fresh agent. Humans are not affected.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class EndsStageAttribute : Attribute;
