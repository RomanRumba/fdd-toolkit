namespace Fdd.Core.Abstractions;

public delegate Task<TResult> HandlerDelegate<TResult>();

/// <summary>
/// Wraps every command handler. Behaviors run in registration order, outermost first.
/// Queries do not go through behaviors.
/// </summary>
public interface IPipelineBehavior<in TCommand, TResult>
    where TCommand : ICommand<TResult>
    where TResult : Result, IFailable<TResult>
{
    Task<TResult> Handle(TCommand command, HandlerDelegate<TResult> next, CancellationToken ct);
}
