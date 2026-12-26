using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Analysis;

/// <summary>
/// Which approved features the caller's AI agent analyzes without being asked (analysis.automatic). The server only names
/// them: it cannot start an agent, so the conversation that approves a feature or starts a session does.
/// </summary>
internal static class AutomaticAnalysis
{
    /// <summary>At most this many in one session, so an old backlog does not use up the user's AI plan.</summary>
    public const int MaxPerSession = 3;

    /// <summary>
    /// How the comment starts that an automatic analysis leaves when it stops without a result. The feature is then not
    /// analyzed automatically again until its write-up changes: else each session would try, and stop, again.
    /// </summary>
    public const string StoppedPrefix = "Automatic analysis stopped:";

    /// <summary>
    /// The features to analyze now, for a human developer: approved, not claimed, not waiting for a confirmation. A feature
    /// of a vision is left to the agent loop, which works on its own branch. With <paramref name="only"/>, just that one.
    /// </summary>
    public static async Task<IReadOnlyList<Guid>> FindAsync(
        FddDbContext db, ICurrentUser user, DateTime now, CancellationToken ct, Guid? only = null)
    {
        var settings = await db.LoadSettingsAsync(user.ProjectId, ct);
        if (!settings.AnalyzeAutomatically)
            return [];
        var isHumanDeveloper = await (
                from pr in db.PersonRoles.AsNoTracking()
                join r in db.Roles.AsNoTracking() on pr.RoleId equals r.Id
                join p in db.People.AsNoTracking() on pr.PersonId equals p.Id
                where pr.PersonId == user.PersonId && pr.ProjectId == user.ProjectId && p.Kind != PersonKind.Agent
                    && (r.Name == BuiltInRoles.Developer || r.Name == BuiltInRoles.SeniorDeveloper)
                select r.Id)
            .AnyAsync(ct);
        if (!isHumanDeveloper)
            return [];

        return await db.WorkItems.AsNoTracking()
            .Where(w => w.ProjectId == user.ProjectId && (only == null || w.Id == only)
                && w.Type == WorkItemType.Feature && w.Status == WorkItemStatus.Accepted && !w.AnalysisAwaitingConfirmation
                && w.VisionId == null
                && (w.ClaimedById == null || w.ClaimExpiresAt <= now)
                && !w.Comments.Any(c => c.Body.StartsWith(StoppedPrefix) && !w.Documents.Any(d => d.CreatedAt > c.CreatedAt)))
            .OrderBy(w => w.Priority == null).ThenBy(w => w.Priority).ThenBy(w => w.CreatedAt)
            .Select(w => w.Id)
            .Take(MaxPerSession)
            .ToListAsync(ct);
    }
}
