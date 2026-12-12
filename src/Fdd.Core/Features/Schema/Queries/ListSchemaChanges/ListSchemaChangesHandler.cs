using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;
using Fdd.Core.Persistence;

namespace Fdd.Core.Features.Schema.Queries.ListSchemaChanges;

internal sealed class ListSchemaChangesHandler(FddDbContext db, ICurrentUser user)
    : IQueryHandler<ListSchemaChangesQuery, IReadOnlyList<SchemaChangeView>>
{
    private static readonly SchemaChangeStatus[] NotYetApplied = [SchemaChangeStatus.Pending, SchemaChangeStatus.Confirmed];

    public async Task<IReadOnlyList<SchemaChangeView>> Handle(ListSchemaChangesQuery query, CancellationToken ct)
    {
        var statuses = query.Statuses is { Count: > 0 } s ? s.ToList() : NotYetApplied.ToList();
        var changes = db.SchemaChanges.Where(c => c.ProjectId == user.ProjectId && statuses.Contains(c.Status));
        if (query.ClassIds is { Count: > 0 } classIds)
        {
            var ids = classIds.ToList();
            changes = changes.Where(c => c.ClassProfileId != null && ids.Contains(c.ClassProfileId.Value));
        }
        return await SchemaChangeReader.Read(db, changes, ct);
    }
}
