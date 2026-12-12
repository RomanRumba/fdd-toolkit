using Fdd.Core.Abstractions;
using Fdd.Core.Integrations;

namespace Fdd.Core.Features.Connections.Queries.GetExternalItem;

/// <summary>
/// Reads one item from a connected tracker, through the server with the stored credentials, for example a ticket a bug
/// report starts from. Returned as plain text. Anyone in the project.
/// </summary>
public sealed record GetExternalItemQuery(Guid ConnectionId, string ExternalId) : IQuery<Result<ExternalIssue>>;
