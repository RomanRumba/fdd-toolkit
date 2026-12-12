using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Settings;

/// <summary>Shared by ChangeSetting and ApplyPreset: writes a value and its audit row.</summary>
internal sealed class SettingWriter(FddDbContext db, ICurrentUser user)
{
    public async Task Write(string key, string value, CancellationToken ct)
    {
        var setting = db.Settings.Local.SingleOrDefault(s => s.ProjectId == user.ProjectId && s.Key == key)
            ?? await db.Settings.SingleOrDefaultAsync(s => s.ProjectId == user.ProjectId && s.Key == key, ct);

        if (setting is null)
        {
            db.Settings.Add(new Setting(user.ProjectId, key, value));
            db.SettingsHistory.Add(new SettingHistory(user.ProjectId, key, oldValue: null, value, user.PersonId));
            return;
        }

        if (setting.Change(value, user.PersonId) is { } history)
            db.SettingsHistory.Add(history);
    }
}
