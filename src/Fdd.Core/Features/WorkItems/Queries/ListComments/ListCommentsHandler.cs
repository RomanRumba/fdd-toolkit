using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.WorkItems.Queries.ListComments;

internal sealed class ListCommentsHandler(FddDbContext db, ICurrentUser user, AgentGuard guard)
    : IQueryHandler<ListCommentsQuery, Result<IReadOnlyList<CommentView>>>
{
    public async Task<Result<IReadOnlyList<CommentView>>> Handle(ListCommentsQuery query, CancellationToken ct)
    {
        var item = await db.WorkItems.AsNoTracking().Include(w => w.Approvals)
            .SingleOrDefaultAsync(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (item is null)
            return Error.NotFound($"No work item {query.WorkItemId} in this project.");

        var comments = await (
                from c in db.WorkItemComments.AsNoTracking()
                join p in db.People.AsNoTracking() on c.AuthorId equals p.Id into authors
                from p in authors.DefaultIfEmpty()
                where c.WorkItemId == query.WorkItemId
                orderby c.CreatedAt
                select new CommentView(c.Id, c.Source, p == null ? null : p.Name, c.Body, c.Severity, c.Evidence, c.IsDismissed, c.CreatedAt, c.Stage))
            .ToListAsync(ct);

        // Each panel expert decides alone: agents do not see the verdicts of a round before all three are in.
        if (await guard.IsAgentAsync(ct)
            && item.OpenPanelRoundNumber(await db.LoadSettingsAsync(user.ProjectId, ct), await guard.AgentIdsAsync(ct)) is { } round)
        {
            return comments.Select(c => IsOfOpenRound(c, round) ? c with { Body = Hidden(round) } : c).ToList();
        }
        return comments;
    }

    private static bool IsOfOpenRound(CommentView comment, int round) => comment.Source switch
    {
        CommentSource.Panel => comment.Body.StartsWith(WorkItem.PanelCommentPrefix(round), StringComparison.Ordinal),
        CommentSource.Handoff => WorkItem.IsPanelJob(comment.Stage),
        _ => false,
    };

    private static string Hidden(int round) =>
        FormattableString.Invariant($"Hidden: panel round {round} is still open. Agents see its verdicts when all three experts gave one.");
}
