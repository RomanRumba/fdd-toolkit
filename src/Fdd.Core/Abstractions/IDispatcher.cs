namespace Fdd.Core.Abstractions;

/// <summary>The single entry point the MCP tools and the CLI use.</summary>
public interface IDispatcher
{
    Task<TResult> Send<TResult>(ICommand<TResult> command, CancellationToken ct = default)
        where TResult : Result, IFailable<TResult>;

    Task<TResult> Query<TResult>(IQuery<TResult> query, CancellationToken ct = default);
}
