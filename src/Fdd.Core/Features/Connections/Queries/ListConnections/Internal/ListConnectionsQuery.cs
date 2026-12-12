using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Integrations;

namespace Fdd.Core.Features.Connections.Queries.ListConnections;

/// <summary>The project's connections and their sync state. Never returns credentials, only whether they are set.</summary>
public sealed record ListConnectionsQuery : IQuery<IReadOnlyList<ConnectionView>>;

public sealed record ConnectionView(
    Guid Id,
    string Name,
    string ServiceType,
    string BaseUrl,
    ConnectionAuthType AuthType,
    bool HasCredentials,
    SyncMapping? Mapping,
    NotificationRules? Notifications,
    int LinkedItems,
    IReadOnlyList<SyncProblem> Problems);

public sealed record SyncProblem(Guid MapId, Guid WorkItemId, string Title, string ExternalId, bool MissingExternally, string? LastFailure, DateTime? LastFailureAt);
