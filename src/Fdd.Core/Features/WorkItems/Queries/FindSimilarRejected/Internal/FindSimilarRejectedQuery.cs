using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Queries.FindSimilarRejected;

/// <summary>
/// The first step of /new-feature: compares an idea with the titles and descriptions of rejected features
/// in this project and returns the closest few, so only those need to be read in full.
/// </summary>
public sealed record FindSimilarRejectedQuery(string Idea, int Limit = 5) : IQuery<IReadOnlyList<RejectedMatch>>;

public sealed record RejectedMatch(Guid Id, string Title, string Description, string? RejectionReason, double Score);
