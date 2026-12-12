using Fdd.Core.Abstractions;
using Fdd.Core.Features.WorkItems.Commands.RequestClarification;

namespace Fdd.Core.Features.WorkItems.Commands.CancelWorkItem;

/// <summary>
/// Cancels a feature or bug at any stage before it ends: the author or a project owner. Its proposed class
/// decisions and notes, and its unapplied schema changes, are discarded. Returns the feature file the agent
/// should delete, if there is one.
/// </summary>
public sealed record CancelWorkItemCommand(Guid WorkItemId, string Reason) : ICommand<Result<FileToRemove>>;
