namespace Fdd.Core.Domain.WorkItems;

/// <summary>Who an approval is requested from: one named person, or anyone holding a role.</summary>
public sealed record ApproverRef
{
    private ApproverRef(Guid? personId, Guid? roleId)
    {
        PersonId = personId;
        RoleId = roleId;
    }

    public Guid? PersonId { get; }
    public Guid? RoleId { get; }

    public static ApproverRef Person(Guid personId) => new(personId, null);

    public static ApproverRef Role(Guid roleId) => new(null, roleId);

    public override string ToString() => PersonId is { } p ? $"person {p}" : $"role {RoleId}";
}
