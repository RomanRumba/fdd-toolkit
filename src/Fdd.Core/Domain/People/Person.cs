namespace Fdd.Core.Domain.People;

/// <summary>
/// Someone involved: a stakeholder, developer, admin and so on. One person per email on a server, shared by every
/// project they are in. Roles (<see cref="PersonRole"/>) and notification settings (<see cref="MemberSettings"/>)
/// are per project.
/// </summary>
public sealed class Person : AggregateRoot
{
    private Person() { }

    public Person(string name, string email, PersonKind kind = PersonKind.Human)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        Name = name.Trim();
        Email = email.Trim();
        Kind = kind;
    }

    public string Name { get; private set; } = "";
    public string Email { get; private set; } = "";

    /// <summary>
    /// A human or an AI agent that works on its own. Agents never add features or confirm completion, and the
    /// project's agent settings say which other steps they may do. Set when the person is added; it never changes.
    /// </summary>
    public PersonKind Kind { get; private set; }

    public bool IsAgent => Kind == PersonKind.Agent;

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
