using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Core.Abstractions;

internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    private static readonly ConcurrentDictionary<Type, object> Invokers = new();

    public Task<TResult> Send<TResult>(ICommand<TResult> command, CancellationToken ct = default)
        where TResult : Result, IFailable<TResult>
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoker = (CommandInvoker<TResult>)Invokers.GetOrAdd(
            command.GetType(),
            static (type, resultType) => Activator.CreateInstance(
                typeof(CommandInvoker<,>).MakeGenericType(type, resultType))!,
            typeof(TResult));
        return invoker.Invoke(command, services, ct);
    }

    public Task<TResult> Query<TResult>(IQuery<TResult> query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoker = (QueryInvoker<TResult>)Invokers.GetOrAdd(
            query.GetType(),
            static (type, resultType) => Activator.CreateInstance(
                typeof(QueryInvoker<,>).MakeGenericType(type, resultType))!,
            typeof(TResult));
        return invoker.Invoke(query, services, ct);
    }

    private abstract class CommandInvoker<TResult>
        where TResult : Result, IFailable<TResult>
    {
        public abstract Task<TResult> Invoke(ICommand<TResult> command, IServiceProvider services, CancellationToken ct);
    }

    private sealed class CommandInvoker<TCommand, TResult> : CommandInvoker<TResult>
        where TCommand : ICommand<TResult>
        where TResult : Result, IFailable<TResult>
    {
        public override Task<TResult> Invoke(ICommand<TResult> command, IServiceProvider services, CancellationToken ct)
        {
            var typed = (TCommand)command;
            var handler = services.GetRequiredService<ICommandHandler<TCommand, TResult>>();
            var behaviors = services.GetServices<IPipelineBehavior<TCommand, TResult>>().Reverse();

            HandlerDelegate<TResult> next = () => handler.Handle(typed, ct);
            foreach (var behavior in behaviors)
            {
                var inner = next;
                next = () => behavior.Handle(typed, inner, ct);
            }
            return next();
        }
    }

    private abstract class QueryInvoker<TResult>
    {
        public abstract Task<TResult> Invoke(IQuery<TResult> query, IServiceProvider services, CancellationToken ct);
    }

    private sealed class QueryInvoker<TQuery, TResult> : QueryInvoker<TResult>
        where TQuery : IQuery<TResult>
    {
        public override Task<TResult> Invoke(IQuery<TResult> query, IServiceProvider services, CancellationToken ct) =>
            services.GetRequiredService<IQueryHandler<TQuery, TResult>>().Handle((TQuery)query, ct);
    }
}
