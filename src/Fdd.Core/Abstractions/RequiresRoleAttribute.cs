namespace Fdd.Core.Abstractions;

/// <summary>
/// The caller must hold at least one of these roles in the current project.
/// Checked by the authorization behavior before anything else runs. Rules that depend on the data
/// (only the author, not your own feature) are checked by the domain instead.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class RequiresRoleAttribute(params string[] roles) : Attribute
{
    public IReadOnlyList<string> Roles { get; } = roles;
}
