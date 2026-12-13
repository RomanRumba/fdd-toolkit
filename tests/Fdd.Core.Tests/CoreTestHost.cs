using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Core.Tests;

/// <summary>The caller the commands run as. Switch with <see cref="CoreTestHost.ActAs"/>.</summary>
internal sealed class TestUser : ICurrentUser
{
    public Guid PersonId { get; set; }
    public Guid ProjectId { get; set; }
    public HashSet<string> Roles { get; set; } = [];

    public bool HasRole(string roleName) => Roles.Contains(roleName);
}

/// <summary>
/// The real Fdd.Core wiring (dispatcher, behaviors, handlers) over an in-memory SQLite database
/// with the migrations applied, and one project. Each Send runs in its own scope, like a tool call.
/// With FDD_TEST_SQLSERVER or FDD_TEST_POSTGRES set, each host gets a new server database instead, deleted at the end.
/// </summary>
internal sealed class CoreTestHost : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly SqliteConnection? _connection;
    private readonly DatabaseSettings? _server = TestDatabase.NewServerDatabase();
    private readonly ServiceProvider _services;
    private readonly Dictionary<Guid, HashSet<string>> _rolesByPerson = [];

    private CoreTestHost(Action<IServiceCollection>? configure)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(Clock);
        if (_server is null)
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            services.AddFddCore(o => o.UseSqlite(_connection).StrictQueries());
        }
        else
        {
            services.AddFddCore(o => o.UseFddDatabase(_server).StrictQueries());
        }
        services.AddSingleton(User);
        services.AddSingleton<ICurrentUser>(User);
        configure?.Invoke(services);
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public FixedClock Clock { get; } = new(new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero));

    public TestUser User { get; } = new();

    public Guid ProjectId { get; private set; }

    /// <summary>The services, e.g. to run the outbox processor.</summary>
    public IServiceProvider Services => _services;

    public static async Task<CoreTestHost> Start(Action<IServiceCollection>? configure = null)
    {
        var host = new CoreTestHost(configure);
        await host.Db(async db =>
        {
            await db.Database.MigrateAsync(Ct);
            var project = new Project("Test project");
            db.Projects.Add(project);
            await db.SaveChangesAsync(Ct);
            host.ProjectId = project.Id;
        });
        host.User.ProjectId = host.ProjectId;
        return host;
    }

    /// <summary>Adds a person holding the given roles in the project.</summary>
    public Task<Guid> AddPerson(string name, params string[] roles) => AddPerson(name, PersonKind.Human, roles);

    /// <summary>Adds an AI agent holding the given roles in the project.</summary>
    public Task<Guid> AddAgent(string name, params string[] roles) => AddPerson(name, PersonKind.Agent, roles);

    private async Task<Guid> AddPerson(string name, PersonKind kind, string[] roles)
    {
        var person = new Person(name, $"{name.Replace(' ', '.').ToLowerInvariant()}@example.test", kind);
        await Db(async db =>
        {
            db.People.Add(person);
            foreach (var role in roles)
                db.PersonRoles.Add(new PersonRole(ProjectId, person.Id, RoleId(role)));
            await db.SaveChangesAsync(Ct);
        });
        _rolesByPerson[person.Id] = [.. roles];
        return person.Id;
    }

    public void ActAs(Guid personId)
    {
        User.PersonId = personId;
        User.Roles = _rolesByPerson[personId];
    }

    public static Guid RoleId(string role) => BuiltInRoles.All.Single(r => r.Name == role).Id;

    public async Task<TResult> Send<TResult>(ICommand<TResult> command)
        where TResult : Result, IFailable<TResult>
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, Ct);
    }

    public async Task<TResult> Query<TResult>(IQuery<TResult> query)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(query, Ct);
    }

    /// <summary>Direct database access for arranging and asserting, in a fresh scope.</summary>
    public async Task Db(Func<FddDbContext, Task> action)
    {
        await using var scope = _services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<FddDbContext>());
    }

    public async Task<T> Db<T>(Func<FddDbContext, Task<T>> read)
    {
        await using var scope = _services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<FddDbContext>());
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
            await Db(db => db.Database.EnsureDeletedAsync(CancellationToken.None));
        await _services.DisposeAsync();
        if (_connection is not null)
            await _connection.DisposeAsync();
    }
}
