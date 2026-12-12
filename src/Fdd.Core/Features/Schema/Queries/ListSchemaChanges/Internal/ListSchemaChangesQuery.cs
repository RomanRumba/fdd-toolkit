using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Schema;
using Fdd.Core.Features.Analysis.Queries.GetAnalysis;

namespace Fdd.Core.Features.Schema.Queries.ListSchemaChanges;

/// <summary>
/// The project's schema change log. By default the changes not yet applied (pending and confirmed), which new
/// proposals must build on; optionally only those on some classes.
/// </summary>
public sealed record ListSchemaChangesQuery(
    IReadOnlyList<Guid>? ClassIds = null,
    IReadOnlyList<SchemaChangeStatus>? Statuses = null) : IQuery<IReadOnlyList<SchemaChangeView>>;
