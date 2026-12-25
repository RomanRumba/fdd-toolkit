using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Panel.Queries.ListPanelExperts;

internal sealed class ListPanelExpertsHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<ListPanelExpertsQuery, PanelSetup>
{
    public async Task<PanelSetup> Handle(ListPanelExpertsQuery query, CancellationToken ct)
    {
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        var own = await db.ProjectExperts.AsNoTracking().Where(e => e.ProjectId == user.ProjectId).OrderBy(e => e.Name)
            .Select(e => new ExpertInfo(e.Name, false, e.Instructions)).ToListAsync(ct);
        return new PanelSetup(
            SettingKeys.ExpertsOfGate.Select(g => new GateExperts(g.Key, g.Value, settings.ExpertsAt(g.Key))).ToList(),
            [.. PanelExperts.BuiltIn.Select(n => new ExpertInfo(n, true, null)), .. own]);
    }
}
