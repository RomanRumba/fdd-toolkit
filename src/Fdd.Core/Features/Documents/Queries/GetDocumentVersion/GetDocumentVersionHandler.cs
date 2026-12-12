using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Documents.Queries.GetDocumentVersion;

internal sealed class GetDocumentVersionHandler(FddDbContext db, ICurrentUser user)
    : IQueryHandler<GetDocumentVersionQuery, Result<DocumentVersion>>
{
    public async Task<Result<DocumentVersion>> Handle(GetDocumentVersionQuery query, CancellationToken ct)
    {
        var inProject = await db.WorkItems.AsNoTracking()
            .AnyAsync(w => w.Id == query.WorkItemId && w.ProjectId == user.ProjectId, ct);
        if (!inProject)
            return Error.NotFound($"No work item {query.WorkItemId} in this project.");

        var documents = db.WorkItemDocuments.AsNoTracking().Where(d => d.WorkItemId == query.WorkItemId);
        var latest = await documents.MaxAsync(d => (int?)d.Version, ct);
        if (latest is null)
            return Error.NotFound("This work item has no saved document yet.");

        var wanted = query.Version ?? latest.Value;
        var document = await documents.SingleOrDefaultAsync(d => d.Version == wanted, ct);
        if (document is null)
            return Error.NotFound($"There is no version {wanted}; the latest is {latest}.");

        var approved = await documents.Where(d => d.IsApprovedVersion).MaxAsync(d => (int?)d.Version, ct);

        // Reading the latest version of a feature that waits for approval again: show what changed, so an approver
        // does not have to read it all a second time.
        var changes = wanted == latest ? await ApprovalChanges.For(db, query.WorkItemId, ct) : null;

        return new DocumentVersion(
            document.WorkItemId, document.Version, latest.Value, approved, document.Content,
            document.CreatedAt, document.IsApprovedVersion, document.IsFinal, changes);
    }
}
