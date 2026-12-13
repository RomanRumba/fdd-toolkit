using Fdd.Core.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Core.Tests.Abstractions;

public sealed class DispatcherTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_command_runs_through_behaviors_in_registration_order()
    {
        var log = new List<string>();
        await using var services = BuildServices(log, s =>
        {
            s.AddScoped<IPipelineBehavior<Ping, Result<string>>>(_ => new LoggingBehavior("outer", log));
            s.AddScoped<IPipelineBehavior<Ping, Result<string>>>(_ => new LoggingBehavior("inner", log));
        });
        await using var scope = services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new Ping("hi"), Ct);

        Assert.Equal("pong: hi", result.Value);
        Assert.Equal(["outer:before", "inner:before", "handler", "inner:after", "outer:after"], log);
    }

    [Fact]
    public async Task A_behavior_can_stop_the_command_before_the_handler()
    {
        var log = new List<string>();
        await using var services = BuildServices(log, s =>
            s.AddScoped<IPipelineBehavior<Ping, Result<string>>>(_ => new DenyBehavior()));
        await using var scope = services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(new Ping("hi"), Ct);

        Assert.Equal(ErrorKind.Denied, result.Error?.Kind);
        Assert.Empty(log);
    }

    [Fact]
    public async Task A_query_goes_straight_to_its_handler()
    {
        var log = new List<string>();
        await using var services = BuildServices(log, _ => { });
        await using var scope = services.CreateAsyncScope();

        var answer = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new Answer(), Ct);

        Assert.Equal(42, answer);
    }

    private static ServiceProvider BuildServices(List<string> log, Action<IServiceCollection> configure)
    {
        // The agent check reads the caller from People, so every scope shares one in-memory database with tables.
        // The open connection keeps it alive, and goes away with the provider.
        var connectionString = $"Data Source=dispatcher-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var keepAlive = new Microsoft.Data.Sqlite.SqliteConnection(connectionString);
        keepAlive.Open();

        var services = new ServiceCollection();
        services.AddSingleton(keepAlive);
        services.AddFddCore(o => o.UseSqlite(connectionString));
        services.AddSingleton<ICurrentUser>(new TestUser());
        services.AddFddHandlers(typeof(DispatcherTests).Assembly);
        services.AddSingleton(log);
        configure(services);
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using (var scope = provider.CreateScope())
            scope.ServiceProvider.GetRequiredService<Fdd.Core.Persistence.FddDbContext>().Database.EnsureCreated();
        return provider;
    }

    public sealed record Ping(string Message) : ICommand<Result<string>>;

    internal sealed class PingHandler(List<string> log) : ICommandHandler<Ping, Result<string>>
    {
        public Task<Result<string>> Handle(Ping command, CancellationToken ct)
        {
            log.Add("handler");
            return Task.FromResult<Result<string>>($"pong: {command.Message}");
        }
    }

    public sealed record Answer : IQuery<int>;

    internal sealed class AnswerHandler : IQueryHandler<Answer, int>
    {
        public Task<int> Handle(Answer query, CancellationToken ct) => Task.FromResult(42);
    }

    private sealed class LoggingBehavior(string name, List<string> log) : IPipelineBehavior<Ping, Result<string>>
    {
        public async Task<Result<string>> Handle(Ping command, HandlerDelegate<Result<string>> next, CancellationToken ct)
        {
            log.Add($"{name}:before");
            var result = await next();
            log.Add($"{name}:after");
            return result;
        }
    }

    private sealed class DenyBehavior : IPipelineBehavior<Ping, Result<string>>
    {
        public Task<Result<string>> Handle(Ping command, HandlerDelegate<Result<string>> next, CancellationToken ct) =>
            Task.FromResult<Result<string>>(Error.Denied("Not allowed."));
    }
}
