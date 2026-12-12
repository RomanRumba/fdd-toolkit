namespace Fdd.Core.Abstractions;

/// <summary>
/// Who is calling, and in which project. Local mode supplies the one local person;
/// remote mode supplies the signed-in person (see Fdd.Mcp/Auth).
/// </summary>
public interface ICurrentUser
{
    Guid PersonId { get; }

    Guid ProjectId { get; }

    bool HasRole(string roleName);
}
