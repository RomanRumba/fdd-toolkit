using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Queries.ListComments;

internal sealed class ListCommentsHandler(FddDbContext db, ICurrentUser user)
    : IQueryHandler<ListCommentsQuery, Result<IReadOnlyList<CommentView>>>
{
    public async Task<Result<IReadOnlyList<CommentView>>> Handle(ListCommentsQuery query, CancellationToken ct)
    {
        if (!await db.WorkItems.AnyAsync(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId, ct))
            return Error.NotFound($"No work item {query.WorkItemId} in this project.");

        var comments = await (
                from c in db.WorkItemComments.AsNoTracking()
                join p in db.People.AsNoTracking() on c.AuthorId equals p.Id into authors
                from p in authors.DefaultIfEmpty()
                where c.WorkItemId == query.WorkItemId
                orderby c.CreatedAt
                select new CommentView(c.Id, c.Source, p == null ? null : p.Name, c.Body, c.Severity, c.Evidence, c.IsDismissed, c.CreatedAt))
            .ToListAsync(ct);
        return comments;
    }
}
