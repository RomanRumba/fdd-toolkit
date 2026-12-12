namespace Fdd.Core.Abstractions;

/// <summary>Marker for anything the dispatcher can run. Use <see cref="ICommand{TResult}"/> or <see cref="IQuery{TResult}"/>.</summary>
public interface IRequest<TResult>;

/// <summary>
/// A write. Runs through the pipeline behaviors (authorization, validation, transaction, outbox).
/// Always returns a <see cref="Result"/> or <see cref="Result{T}"/>, so a behavior can stop it with an error.
/// </summary>
public interface ICommand<TResult> : IRequest<TResult>
    where TResult : Result, IFailable<TResult>;
