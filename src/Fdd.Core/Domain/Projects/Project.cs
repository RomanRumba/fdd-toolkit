namespace Fdd.Core.Domain.Projects;

/// <summary>
/// A project the database serves. Local mode has one; a central database serves many.
/// Settings, class profiles, work items, connections and role assignments belong to a project.
/// </summary>
public sealed class Project : AggregateRoot
{
    private Project() { }

    public Project(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
    }

    public string Name { get; private set; } = "";
}
