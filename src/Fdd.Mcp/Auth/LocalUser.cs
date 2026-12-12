using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Mcp.Hosting;

namespace Fdd.Mcp.Auth;

/// <summary>
/// The caller in local (stdio) mode: the one configured person. Roles are read from the database
/// once per tool call, so a role change applies on the next call.
/// </summary>
internal sealed class LocalUser(FddServerOptions options, FddDbContext db) : ICurrentUser
{
    private HashSet<string>? _roles;

    public Guid PersonId => options.PersonId;

    public Guid ProjectId => options.ProjectId;

    public bool HasRole(string roleName) => (_roles ??= RoleLookup.For(db, PersonId, ProjectId)).Contains(roleName);
}
