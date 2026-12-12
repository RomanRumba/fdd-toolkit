using System.Net.Http.Headers;
using System.Text.Json;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Fdd.Mcp.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;

namespace Fdd.Mcp.Tests;

/// <summary>
/// The real team server (HttpHost) on an in-memory test server, over a throwaway SQLite file, wired exactly as in
/// production: requests and the outbox worker run at the same time on connections of their own. Clients are real
/// MCP clients talking streamable HTTP with a personal access token.
/// </summary>
internal sealed class HttpTestHost : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DatabaseSettings _database = TestDatabase.New("fdd-http-tests");
    private readonly List<IAsyncDisposable> _clients = [];
    private WebApplication _app = null!;

    public TestServer Server => _app.GetTestServer();

    /// <param name="settings">Server settings, as appsettings.json would give them, e.g. the limits.</param>
    public static async Task<HttpTestHost> Start(IDictionary<string, string?>? settings = null)
    {
        var host = new HttpTestHost();
        host._app = HttpHost.Build(TestDatabase.Arguments(host._database), configureHost: b =>
        {
            b.WebHost.UseTestServer();
            b.Logging.ClearProviders();
            if (settings is not null)
                b.Configuration.AddInMemoryCollection(settings);
        });
        await HttpHost.MigrateAsync(host._app);
        await host._app.StartAsync(Ct);
        return host;
    }

    /// <summary>Direct database access for arranging and asserting, in a fresh scope.</summary>
    public async Task<T> Db<T>(Func<FddDbContext, Task<T>> use)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<FddDbContext>());
    }

    public async Task<Guid> AddProject(string name)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        var project = new Project(name);
        db.Projects.Add(project);
        await db.SaveChangesAsync(Ct);
        return project.Id;
    }

    /// <summary>Adds (or reuses) a person with roles in a project, and returns a fresh token for them.</summary>
    public async Task<string> AddPerson(Guid projectId, string name, params string[] roles)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        var email = $"{name.ToLowerInvariant()}@example.test";
        var person = await db.People.SingleOrDefaultAsync(p => p.Email == email, Ct);
        if (person is null)
        {
            person = new Person(name, email);
            db.People.Add(person);
        }
        foreach (var role in roles)
            db.PersonRoles.Add(new PersonRole(projectId, person.Id, BuiltInRoles.All.Single(r => r.Name == role).Id));
        await db.SaveChangesAsync(Ct);

        var issued = await scope.ServiceProvider.GetRequiredService<TokenService>().CreateAsync(projectId, email, "test", null, Ct);
        return issued.Value.Token;
    }

    public async Task RevokeAll()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        await db.PersonTokens.ExecuteUpdateAsync(t => t.SetProperty(x => x.RevokedAt, DateTime.UtcNow), Ct);
    }

    public HttpClient Http(string? token = null)
    {
        var http = Server.CreateClient();
        if (token is not null)
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    /// <summary>An MCP client signed in with <paramref name="token"/>.</summary>
    public async Task<McpClient> Client(string token)
    {
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(Server.BaseAddress, HttpHost.McpPath),
            TransportMode = HttpTransportMode.StreamableHttp,
        }, Http(token), ownsHttpClient: true);
        var client = await McpClient.CreateAsync(transport, cancellationToken: Ct);
        _clients.Add(client);
        return client;
    }

    public static async Task<ToolCall> Call(McpClient client, string tool, object? arguments = null)
    {
        var args = arguments is null
            ? new Dictionary<string, object?>()
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(arguments))!;
        return new ToolCall(await client.CallToolAsync(tool, args, cancellationToken: Ct));
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
            await client.DisposeAsync();
        if (_app is not null)
        {
            await _app.StopAsync(CancellationToken.None);
            await _app.DisposeAsync();
        }
        await TestDatabase.Remove(_database);
    }
}
