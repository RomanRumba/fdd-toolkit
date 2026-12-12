using Fdd.Core.Domain.Integrations;
using Fdd.Core.Security;

namespace Fdd.Core.Integrations;

/// <summary>What the toolkit sends about a work item: its full current state, so a missed update heals on the next.</summary>
public sealed record ExternalItem(string Title, string? Description, int? Priority, string? State);

public sealed record ExternalRef(string Id, string? Url);

/// <summary>An item read from a tracker, as plain text, e.g. a ticket a bug report starts from.</summary>
public sealed record ExternalIssue(string Id, string Title, string? Description, string? ReproSteps, string? State, string? Url);

/// <summary>A connection with its credentials decrypted. Lives only inside one sync call.</summary>
public sealed record TrackerConnection(string BaseUrl, ConnectionAuthType AuthType, Credentials? Credentials);

/// <summary>An issue tracker the server can push work items to. One implementation per service type.</summary>
public interface IExternalTracker
{
    string ServiceType { get; }

    Task<ExternalRef> CreateAsync(TrackerConnection connection, SyncMapping mapping, ExternalItem item, CancellationToken ct);

    /// <exception cref="ExternalItemMissingException">The item was deleted in the tracker.</exception>
    Task UpdateAsync(TrackerConnection connection, SyncMapping mapping, string externalId, ExternalItem item, CancellationToken ct);

    /// <summary>Reads one item, for example to start a bug report from a ticket.</summary>
    /// <exception cref="ExternalItemMissingException">There is no such item.</exception>
    Task<ExternalIssue> GetAsync(TrackerConnection connection, string externalId, CancellationToken ct);
}

/// <summary>The external item no longer exists. A person decides whether to recreate it.</summary>
public sealed class ExternalItemMissingException(string externalId) : Exception($"External item {externalId} no longer exists.");

/// <summary>The tracker refused or could not be reached. The message is safe to store: it never holds credentials.</summary>
public sealed class ExternalSyncException(string message) : Exception(message);
