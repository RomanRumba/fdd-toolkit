using Fdd.Core.Domain.People;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.People;

internal static class MemberSettingsStore
{
    /// <summary>A person's settings in a project, created when they have none yet.</summary>
    public static async Task<MemberSettings> ForAsync(FddDbContext db, Guid projectId, Guid personId, CancellationToken ct)
    {
        var settings = db.MemberSettings.Local.SingleOrDefault(m => m.ProjectId == projectId && m.PersonId == personId)
            ?? await db.MemberSettings.SingleOrDefaultAsync(m => m.ProjectId == projectId && m.PersonId == personId, ct);
        if (settings is null)
        {
            settings = new MemberSettings(projectId, personId);
            db.MemberSettings.Add(settings);
        }
        return settings;
    }
}
