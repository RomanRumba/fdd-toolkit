using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Settings.Commands.ChangeSetting;

internal sealed class ChangeSettingHandler(FddDbContext db, ICurrentUser user)
    : ICommandHandler<ChangeSettingCommand, Result>
{
    public async Task<Result> Handle(ChangeSettingCommand command, CancellationToken ct)
    {
        var definition = SettingKeys.Definitions[command.Key];
        var value = definition.Normalize(command.Value).Value!;
        if (definition.Kind == SettingKind.Experts)
        {
            var own = await db.ProjectExperts.AsNoTracking().Where(e => e.ProjectId == user.ProjectId).Select(e => e.Name).ToListAsync(ct);
            List<string> known = [.. PanelExperts.BuiltIn, .. own];
            if (PanelExperts.Parse(value).FirstOrDefault(n => !known.Contains(n)) is { } unknown)
                return Error.Invalid($"No expert \"{unknown}\" in this project. Experts: {string.Join(", ", known)}. Add your own with set_panel_expert.");
        }
        await new SettingWriter(db, user).Write(command.Key, value, ct);
        return Result.Ok();
    }
}
