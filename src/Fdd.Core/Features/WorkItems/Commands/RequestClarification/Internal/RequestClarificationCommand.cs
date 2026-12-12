using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;

namespace Fdd.Core.Features.WorkItems.Commands.RequestClarification;

/// <summary>
/// Developers send a feature back to stakeholders as too vague or unworkable, with a comment. Pass the feature
/// file's current content so it is saved back as a new version. Returns the path of the feature file the agent
/// should now delete from the repo, if there is one.
/// </summary>
[RequiresRole(BuiltInRoles.Developer, BuiltInRoles.SeniorDeveloper)]
public sealed record RequestClarificationCommand(Guid WorkItemId, string Comment, string? CurrentFileContent)
    : ICommand<Result<FileToRemove>>;

/// <summary>A feature file that is no longer tracked; the agent deletes it from the repo. Null when there was none.</summary>
public sealed record FileToRemove(string? Path);
