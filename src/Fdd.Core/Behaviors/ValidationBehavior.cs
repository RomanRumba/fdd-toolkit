using Fdd.Core.Abstractions;

namespace Fdd.Core.Behaviors;

/// <summary>Runs every validator for the command and refuses it with all problems listed at once.</summary>
internal sealed class ValidationBehavior<TCommand, TResult>(IEnumerable<IValidator<TCommand>> validators)
    : IPipelineBehavior<TCommand, TResult>
    where TCommand : ICommand<TResult>
    where TResult : Result, IFailable<TResult>
{
    public Task<TResult> Handle(TCommand command, HandlerDelegate<TResult> next, CancellationToken ct)
    {
        var problems = validators.SelectMany(v => v.Validate(command)).ToList();
        return problems.Count == 0
            ? next()
            : Task.FromResult(TResult.Failure(Error.Invalid(string.Join(" ", problems))));
    }
}
