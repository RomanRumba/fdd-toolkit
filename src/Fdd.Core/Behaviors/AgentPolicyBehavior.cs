using System.Reflection;
using Fdd.Core.Abstractions;
using Fdd.Core.Security;

namespace Fdd.Core.Behaviors;

/// <summary>
/// Refuses an agent's command when it is for humans only (<see cref="HumanOnlyAttribute"/>), when agents are turned
/// off, or when the project's agent setting for the step (<see cref="AgentStepAttribute"/>) is off. Humans pass.
/// Runs after the role check.
/// </summary>
internal sealed class AgentPolicyBehavior<TCommand, TResult>(AgentGuard guard) : IPipelineBehavior<TCommand, TResult>
    where TCommand : ICommand<TResult>
    where TResult : Result, IFailable<TResult>
{
    private static readonly HumanOnlyAttribute? HumanOnly = typeof(TCommand).GetCustomAttribute<HumanOnlyAttribute>();
    private static readonly AgentStepAttribute? Step = typeof(TCommand).GetCustomAttribute<AgentStepAttribute>();

    public async Task<TResult> Handle(TCommand command, HandlerDelegate<TResult> next, CancellationToken ct)
    {
        if (!await guard.IsAgentAsync(ct))
            return await next();
        if (HumanOnly is not null)
            return TResult.Failure(Error.Denied($"Only a human can do this: {HumanOnly.Reason}"));
        return await guard.CheckAsync(Step?.SettingKey, ct) is { } refused
            ? TResult.Failure(refused)
            : await next();
    }
}
