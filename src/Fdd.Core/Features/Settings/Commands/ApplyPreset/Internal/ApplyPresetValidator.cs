using Fdd.Core.Abstractions;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Settings.Commands.ApplyPreset;

internal sealed class ApplyPresetValidator : IValidator<ApplyPresetCommand>
{
    public IEnumerable<string> Validate(ApplyPresetCommand command)
    {
        if (!Presets.All.ContainsKey(command.Preset ?? ""))
            yield return $"Unknown preset \"{command.Preset}\". Choose one of: {string.Join(", ", Presets.All.Keys)}.";
    }
}
