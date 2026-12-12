using System.Reflection;
using Fdd.Core.Abstractions;

namespace Fdd.Core.Behaviors;

/// <summary>
/// Refuses a command whose <see cref="RequiresRoleAttribute"/> the caller does not meet.
/// Runs first, so nothing else is touched for a caller without the role.
/// </summary>
internal sealed class AuthorizationBehavior<TCommand, TResult>(ICurrentUser user) : IPipelineBehavior<TCommand, TResult>
    where TCommand : ICommand<TResult>
    where TResult : Result, IFailable<TResult>
{
    private static readonly RequiresRoleAttribute? Required = typeof(TCommand).GetCustomAttribute<RequiresRoleAttribute>();

    public Task<TResult> Handle(TCommand command, HandlerDelegate<TResult> next, CancellationToken ct)
    {
        if (Required is null || Required.Roles.Any(user.HasRole))
            return next();

        return Task.FromResult(TResult.Failure(Error.Denied(
            $"This needs one of these roles in the project: {string.Join(", ", Required.Roles)}.")));
    }
}
