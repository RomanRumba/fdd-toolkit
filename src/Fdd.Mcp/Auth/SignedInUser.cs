using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Microsoft.AspNetCore.Http;

namespace Fdd.Mcp.Auth;

/// <summary>
/// The caller in team (HTTP) mode: the person whose token signed in the request, in the token's project.
/// Roles are read from the database once per request, so a role change applies on the next call.
/// </summary>
internal sealed class SignedInUser(IHttpContextAccessor http, FddDbContext db) : ICurrentUser
{
    private HashSet<string>? _roles;

    public Guid PersonId => Claim(TokenAuthentication.PersonClaim);

    public Guid ProjectId => Claim(TokenAuthentication.ProjectClaim);

    public bool HasRole(string roleName) => (_roles ??= RoleLookup.For(db, PersonId, ProjectId)).Contains(roleName);

    private Guid Claim(string type) =>
        http.HttpContext?.User.FindFirst(type)?.Value is { } value && Guid.TryParse(value, out var id)
            ? id
            : throw new InvalidOperationException("No one is signed in on this request.");
}
