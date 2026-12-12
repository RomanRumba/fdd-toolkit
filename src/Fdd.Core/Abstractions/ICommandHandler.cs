namespace Fdd.Core.Abstractions;

/// <summary>
/// Handles one command. It loads what it needs, calls the domain, and returns. It never calls
/// SaveChanges: the transaction behavior saves once, after the handler succeeds.
/// </summary>
public interface ICommandHandler<in TCommand, TResult>
    where TCommand : ICommand<TResult>
    where TResult : Result, IFailable<TResult>
{
    Task<TResult> Handle(TCommand command, CancellationToken ct);
}
