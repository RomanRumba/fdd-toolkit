namespace Fdd.Core.Domain.People;

/// <summary>
/// Someone involved: a stakeholder, developer, admin and so on. One person per email on a server, shared by every
/// project they are in. Roles (<see cref="PersonRole"/>) and notification settings (<see cref="MemberSettings"/>)
/// are per project.
/// </summary>
public sealed class Person : AggregateRoot
{
    private Person() { }

    public Person(string name, string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        Name = name.Trim();
        Email = email.Trim();
    }

    public string Name { get; private set; } = "";
    public string Email { get; private set; } = "";

    /// <summary>The identity used to sign in to a remote server.</summary>
    public string? ExternalIdentity { get; private set; }

    /// <summary>Changes the given fields; null or empty leaves a field as it is.</summary>
    public void Update(string? name, string? email)
    {
        if (!string.IsNullOrWhiteSpace(name))
            Name = name.Trim();
        if (!string.IsNullOrWhiteSpace(email))
            Email = email.Trim();
    }
}
