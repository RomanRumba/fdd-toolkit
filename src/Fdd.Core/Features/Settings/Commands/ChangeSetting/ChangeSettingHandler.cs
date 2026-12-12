using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Settings.Commands.ChangeSetting;

internal sealed class ChangeSettingHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<ChangeSettingCommand, Result>
{
    public async Task<Result> Handle(ChangeSettingCommand command, CancellationToken ct)
    {
        var value = SettingKeys.Definitions[command.Key].Normalize(command.Value).Value!;
        await new SettingWriter(db, user).Write(command.Key, value, ct);
        return Result.Ok();
    }
}
