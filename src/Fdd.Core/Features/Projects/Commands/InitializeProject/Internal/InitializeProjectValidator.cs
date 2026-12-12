using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Settings;

namespace Fdd.Core.Features.Projects.Commands.InitializeProject;

internal sealed class InitializeProjectValidator : IValidator<InitializeProjectCommand>
{
    public IEnumerable<string> Validate(InitializeProjectCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.ProjectName))
            yield return "A project name is required.";
        if (string.IsNullOrWhiteSpace(command.PersonName))
            yield return "Your name is required.";
        if (string.IsNullOrWhiteSpace(command.Email) || !command.Email.Contains('@'))
            yield return "A valid email is required.";
        if (!Presets.All.ContainsKey(command.Preset ?? ""))
            yield return $"Unknown preset \"{command.Preset}\". Choose one of: {string.Join(", ", Presets.All.Keys)}.";
        if (command.Roles.Count == 0)
            yield return "Give yourself at least one role.";

        var known = BuiltInRoles.All.Select(r => r.Name).ToHashSet();
        var unknown = command.Roles.Where(r => !known.Contains(r)).ToList();
        if (unknown.Count > 0)
            yield return $"Unknown role(s): {string.Join(", ", unknown)}. Roles: {string.Join(", ", known)}.";
    }
}
