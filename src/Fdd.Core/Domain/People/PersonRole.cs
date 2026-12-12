namespace Fdd.Core.Domain.People;

/// <summary>A role a person holds in a project. A person can hold several.</summary>
public sealed class PersonRole : Entity
{
    private PersonRole() { }

    public PersonRole(Guid projectId, Guid personId, Guid roleId)
    {
        ProjectId = projectId;
        PersonId = personId;
        RoleId = roleId;
    }

    public Guid ProjectId { get; private set; }
    public Guid PersonId { get; private set; }
    public Guid RoleId { get; private set; }
}
