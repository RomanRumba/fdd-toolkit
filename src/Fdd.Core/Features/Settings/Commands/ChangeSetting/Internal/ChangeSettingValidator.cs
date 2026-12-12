using Fdd.Core.Abstractions;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Settings.Commands.ChangeSetting;

internal sealed class ChangeSettingValidator : IValidator<ChangeSettingCommand>
{
    public IEnumerable<string> Validate(ChangeSettingCommand command)
    {
        if (!SettingKeys.Definitions.TryGetValue(command.Key ?? "", out var definition))
        {
            yield return $"Unknown setting \"{command.Key}\". Known settings: {string.Join(", ", SettingKeys.Definitions.Keys)}.";
            yield break;
        }

        if (definition.Normalize(command.Value).Problem is { } problem)
            yield return $"{command.Key}: {problem}";
    }
}
