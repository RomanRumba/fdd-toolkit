using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.CodeSync.Queries.GetCodeSync;

internal sealed class GetCodeSyncHandler(FddDbContext db, ICurrentUser user) : IQueryHandler<GetCodeSyncQuery, Result<CodeSyncView>>
{
    public async Task<Result<CodeSyncView>> Handle(GetCodeSyncQuery query, CancellationToken ct)
    {
        var latest = await (
                from s in db.CodeSyncPoints.AsNoTracking()
                join p in db.People on s.SyncedById equals p.Id
                where s.ProjectId == user.ProjectId
                orderby s.Number descending
                select new { s.Commit, s.Branch, s.Summary, p.Name, s.CreatedAt, s.Number })
            .FirstOrDefaultAsync(ct);
        return latest is null
            ? new CodeSyncView(false)
            : new CodeSyncView(true, latest.Commit, latest.Branch, latest.Summary, latest.Name, latest.CreatedAt, latest.Number);
    }
}
