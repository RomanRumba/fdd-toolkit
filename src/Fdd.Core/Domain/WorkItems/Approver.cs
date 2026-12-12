namespace Fdd.Core.Domain.WorkItems;

/// <summary>The person recording a decision, with the role ids they hold in the item's project.</summary>
public sealed record Approver(Guid PersonId, IReadOnlySet<Guid> RoleIds);
