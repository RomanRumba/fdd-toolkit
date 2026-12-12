using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Settings.Queries.GetSettings;

internal sealed class GetSettingsHandler(FddDbContext db, ICurrentUser user)
    : IQueryHandler<GetSettingsQuery, IReadOnlyList<SettingValue>>
{
    public async Task<IReadOnlyList<SettingValue>> Handle(GetSettingsQuery query, CancellationToken ct)
    {
        var saved = await db.Settings.AsNoTracking()
            .Where(s => s.ProjectId == user.ProjectId)
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        var effective = ProjectSettings.From(saved);

        return SettingKeys.Definitions
            .Select(d => new SettingValue(
                d.Key,
                effective[d.Key],
                IsDefault: !saved.ContainsKey(d.Key),
                Kind: d.Value.Kind.ToString().ToLowerInvariant(),
                d.Value.Choices))
            .ToList();
    }
}
