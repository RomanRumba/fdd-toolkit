using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.Settings.Queries.GetSettings;

/// <summary>Every rule setting of the current project, with its value and whether it is still the default.</summary>
public sealed record GetSettingsQuery : IQuery<IReadOnlyList<SettingValue>>;

public sealed record SettingValue(string Key, string Value, bool IsDefault, string Kind, IReadOnlyList<string>? Choices);
