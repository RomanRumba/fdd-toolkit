using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.AddComment;

/// <summary>
/// Adds feedback to a work item's comment thread. Anyone in the project can comment; comments live only in the
/// database, never in the feature file. Returns the comment id.
/// </summary>
public sealed record AddCommentCommand(Guid WorkItemId, string Body) : ICommand<Result<Guid>>;
