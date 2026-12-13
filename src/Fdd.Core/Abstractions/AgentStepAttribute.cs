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
