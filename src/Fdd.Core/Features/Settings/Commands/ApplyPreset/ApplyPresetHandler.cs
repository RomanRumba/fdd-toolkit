using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Settings.Commands.ApplyPreset;

internal sealed class ApplyPresetHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<ApplyPresetCommand, Result>
{
    public async Task<Result> Handle(ApplyPresetCommand command, CancellationToken ct)
    {
        var writer = new SettingWriter(db, user);
        foreach (var (key, value) in Presets.All[command.Preset])
            await writer.Write(key, value, ct);
        return Result.Ok();
    }
}
