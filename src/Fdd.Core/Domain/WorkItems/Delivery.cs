namespace Fdd.Core.Domain.WorkItems;

/// <summary>Code built outside the toolkit that delivers a feature.</summary>
/// <param name="Source">The pull request (its URL) or the commit.</param>
/// <param name="At">When it was merged or committed.</param>
/// <param name="Content">What the code does: the feature's final write-up.</param>
public sealed record Delivery(string Source, DateTime At, string Content, Guid? OwnerClassId, IReadOnlyList<Guid> ClassIds);
