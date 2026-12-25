using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;

namespace Fdd.Core.Domain.Projects;

/// <summary>
/// An expert that the project adds to its agent panels. The instructions say what the expert checks and when a human must
/// decide. Only humans write them: they are kept here and not in the repository, so an agent cannot make its own check weaker.
/// </summary>
public sealed class ProjectExpert : Entity
{
    public const int InstructionsMinLength = 40;
    public const int InstructionsLength = 8000;

    private ProjectExpert() { }

    private ProjectExpert(Guid projectId, string name)
    {
        ProjectId = projectId;
        Name = name;
    }

    public Guid ProjectId { get; private set; }
    public string Name { get; private set; } = "";
    public string Instructions { get; private set; } = "";
    public Guid ChangedById { get; private set; }

    public static Result<ProjectExpert> Create(Guid projectId, string? name, string? instructions, Guid by)
    {
        var id = name?.Trim().ToLowerInvariant();
        if (!PanelExperts.IsName(id))
            return Error.Invalid($"The name of an expert has small letters, digits and hyphens, starts with a letter and has at most {PanelExperts.NameLength} characters, for example: performance.");
        if (PanelExperts.BuiltIn.Contains(id!))
            return Error.Invalid($"\"{id}\" is a built-in expert. Choose a different name.");
        var expert = new ProjectExpert(projectId, id!);
        var changed = expert.Change(instructions, by);
        return changed.IsSuccess ? expert : changed.Error;
    }

    public Result Change(string? instructions, Guid by)
    {
        var text = instructions?.Trim() ?? "";
        if (text.Length is < InstructionsMinLength or > InstructionsLength)
            return Error.Invalid($"Write what the expert checks, what an agent can fix, and when a human must decide: {InstructionsMinLength} to {InstructionsLength} characters.");
        Instructions = text;
        ChangedById = by;
        return Result.Ok();
    }
}
