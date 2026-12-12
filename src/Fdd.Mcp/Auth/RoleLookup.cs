using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Mcp.Auth;

internal static class RoleLookup
{
    /// <summary>The names of the roles a person holds in a project.</summary>
    public static HashSet<string> For(FddDbContext db, Guid personId, Guid projectId) =>
        (
            from pr in db.PersonRoles.AsNoTracking()
            join r in db.Roles.AsNoTracking() on pr.RoleId equals r.Id
            where pr.PersonId == personId && pr.ProjectId == projectId
            select r.Name)
        .ToHashSet();
}
