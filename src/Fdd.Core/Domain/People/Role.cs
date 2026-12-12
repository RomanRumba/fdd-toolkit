namespace Fdd.Core.Domain.People;

public sealed class Role : Entity
{
    private Role() { }

    public Role(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }

    internal Role(Guid id, string name, bool isBuiltIn) : this(name)
    {
        Id = id;
        IsBuiltIn = isBuiltIn;
    }

    public string Name { get; private set; } = "";

    /// <summary>One of the initial roles. Built-in roles cannot be removed.</summary>
    public bool IsBuiltIn { get; private set; }
}

/// <summary>
/// The initial roles, seeded with fixed ids so rules can refer to them.
/// "Admins" in the design doc means <see cref="Sysadmin"/> and <see cref="DbaAdmin"/>.
/// </summary>
public static class BuiltInRoles
{
    public const string Stakeholder = "stakeholder";
    public const string Ceo = "ceo";
    public const string Developer = "developer";
    public const string SeniorDeveloper = "senior-developer";
    public const string Sysadmin = "sysadmin";
    public const string DbaAdmin = "dba-admin";
    public const string ProjectOwner = "project-owner";

    public static readonly IReadOnlyList<Role> All =
    [
        new(new Guid("0193a000-0000-7000-8000-000000000001"), Stakeholder, isBuiltIn: true),
        new(new Guid("0193a000-0000-7000-8000-000000000002"), Ceo, isBuiltIn: true),
        new(new Guid("0193a000-0000-7000-8000-000000000003"), Developer, isBuiltIn: true),
        new(new Guid("0193a000-0000-7000-8000-000000000004"), SeniorDeveloper, isBuiltIn: true),
        new(new Guid("0193a000-0000-7000-8000-000000000005"), Sysadmin, isBuiltIn: true),
        new(new Guid("0193a000-0000-7000-8000-000000000006"), DbaAdmin, isBuiltIn: true),
        new(new Guid("0193a000-0000-7000-8000-000000000007"), ProjectOwner, isBuiltIn: true),
    ];

    /// <summary>Who may change roles, people, connections and settings: admins, the CEO and project owners.</summary>
    public static readonly IReadOnlyList<string> Administrators = [Sysadmin, DbaAdmin, Ceo, ProjectOwner];
}
