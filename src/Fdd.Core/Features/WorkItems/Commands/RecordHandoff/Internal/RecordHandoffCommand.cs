using Fdd.Core.Abstractions;

namespace Fdd.Core.Features.WorkItems.Commands.RecordHandoff;

/// <summary>
/// What a stage leaves for the next one: the next stage starts with a fresh agent that saw none of the work. Agents
/// record one before they end a stage (save an analysis or a design, submit code for review, assess or fix a bug, or
/// update a feature); humans may. Returns the comment id.
/// </summary>
public sealed record RecordHandoffCommand(Guid WorkItemId, string Job, string Text) : ICommand<Result<Guid>>;
