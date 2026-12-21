using System.Reflection;
using Fdd.Core.Abstractions;
using Fdd.Core.Security;

namespace Fdd.Core.Behaviors;

/// <summary>
/// Refuses an agent's command when it is for humans only (<see cref="HumanOnlyAttribute"/>), when it decides a review
/// gate alone (<see cref="DecidesGateAttribute"/>), when agents are turned off, when the project's agent setting for the
/// step (<see cref="AgentStepAttribute"/>) is off, or when it ends a stage without a hand-off
/// (<see cref="EndsStageAttribute"/>). Humans pass.
/// Runs after the role check.
/// </summary>
internal sealed class AgentPolicyBehavior<TCommand, TResult>(AgentGuard guard) : IPipelineBehavior<TCommand, TResult>
    where TCommand : ICommand<TResult>
    where TResult : Result, IFailable<TResult>
{
    private static readonly HumanOnlyAttribute? HumanOnly = typeof(TCommand).GetCustomAttribute<HumanOnlyAttribute>();
    private static readonly AgentStepAttribute? Step = typeof(TCommand).GetCustomAttribute<AgentStepAttribute>();
    private static readonly bool DecidesGate = typeof(TCommand).IsDefined(typeof(DecidesGateAttribute));
    private static readonly PropertyInfo? EndsStageOf = typeof(TCommand).IsDefined(typeof(EndsStageAttribute))
        ? typeof(TCommand).GetProperty("WorkItemId") ?? throw new InvalidOperationException($"{typeof(TCommand).Name} ends a stage but has no WorkItemId.")
        : null;

    public async Task<TResult> Handle(TCommand command, HandlerDelegate<TResult> next, CancellationToken ct)
    {
        if (!await guard.IsAgentAsync(ct))
            return await next();
        if (HumanOnly is not null)
            return TResult.Failure(Error.Denied($"Only a human can do this: {HumanOnly.Reason}"));
        if (DecidesGate)
            return TResult.Failure(Error.Denied(AgentGuard.GateRefusal));
        if (await guard.CheckAsync(Step?.SettingKey, ct) is { } refused)
            return TResult.Failure(refused);
        if (EndsStageOf?.GetValue(command) is Guid workItemId && await guard.HandoffMissingAsync(workItemId, ct) is { } missing)
            return TResult.Failure(missing);
        return await next();
    }
}
