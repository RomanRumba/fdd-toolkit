using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Attachments.Queries.ListAttachments;

internal sealed class ListAttachmentsHandler(FddDbContext db, ICurrentUser user)
    : IQueryHandler<ListAttachmentsQuery, Result<IReadOnlyList<AttachmentView>>>
{
    public async Task<Result<IReadOnlyList<AttachmentView>>> Handle(ListAttachmentsQuery query, CancellationToken ct)
    {
        if (!await db.WorkItems.AnyAsync(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId, ct))
            return Error.NotFound($"No work item {query.WorkItemId} in this project.");

        var rows = await (
                from a in db.Attachments.AsNoTracking()
                join c in db.ExternalConnections.AsNoTracking() on a.ConnectionId equals c.Id
                join p in db.People.AsNoTracking() on a.AddedById equals p.Id into people
                from p in people.DefaultIfEmpty()
                where a.WorkItemId == query.WorkItemId
                orderby a.CreatedAt
                select new { a.Id, a.FileName, a.ContentType, a.Description, AddedBy = p == null ? null : p.Name, a.CreatedAt, c.Name, c.BaseUrl, a.Location })
            .ToListAsync(ct);

        return rows.Select(r =>
        {
            var path = AttachmentStore.FullPath(r.BaseUrl, r.Location);
            return new AttachmentView(r.Id, r.FileName, r.ContentType, r.Description, r.AddedBy, r.CreatedAt, r.Name, path,
                AttachmentStore.OnDisk(r.BaseUrl, path));
        }).ToList();
    }
}
