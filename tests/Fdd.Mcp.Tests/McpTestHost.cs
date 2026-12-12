using System.IO.Pipelines;
using System.Text.Json;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.Projects;
using Fdd.Core.Persistence;
using Fdd.Mcp.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Fdd.Mcp.Tests;

/// <summary>
/// The real fdd MCP server, wired as in local mode, with a real MCP client talking to it over in-memory pipes
/// instead of stdin/stdout. The database is a throwaway SQLite file with the migrations applied, so tool calls and
/// the outbox worker each get their own connection, as in production.
/// </summary>
internal sealed class McpTestHost : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FddServerOptions _options = new()
    {
        Database = TestDatabase.New("fdd-mcp-tests"),
    };
    private IHost _host = null!;

    public McpClient Client { get; private set; } = null!;

    public Guid ProjectId => _options.ProjectId;

    public static async Task<McpTestHost> Start(Func<McpTestHost, FddDbContext, Task>? seed = null)
    {
        var test = new McpTestHost();
        await test.StartCore(seed);
        return test;
    }

    private async Task StartCore(Func<McpTestHost, FddDbContext, Task>? seed)
    {
        FddDatabase.PrepareLocation(_options.Database);
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [] });
        builder.Logging.ClearProviders();
        builder.Services
            .AddFddMcpServer(_options, db => db.UseFddDatabase(_options.Database).ConfigureWarnings(w => w.Throw(
                Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.MultipleCollectionIncludeWarning,
                Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.RowLimitingOperationWithoutOrderByWarning)))
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream());
        _host = builder.Build();

        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
            await db.Database.MigrateAsync(Ct);
            var project = new Project("Test project");
            db.Projects.Add(project);
            await db.SaveChangesAsync(Ct);
            _options.ProjectId = project.Id;
            if (seed is not null)
                await seed(this, db);
        }

        await _host.StartAsync(Ct);
        Client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()),
            cancellationToken: Ct);
    }

    /// <summary>Adds a person with roles in the project, directly in the database.</summary>
    public async Task<Guid> AddPerson(string name, params string[] roles)
    {
        await using var scope = _host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        var person = new Person(name, $"{name.Replace(' ', '.').ToLowerInvariant()}@example.test");
        db.People.Add(person);
        foreach (var role in roles)
            db.PersonRoles.Add(new PersonRole(ProjectId, person.Id, BuiltInRoles.All.Single(r => r.Name == role).Id));
        await db.SaveChangesAsync(Ct);
        return person.Id;
    }

    /// <summary>Switches the local person the server acts as, as if another developer ran the agent.</summary>
    public void ActAs(Guid personId) => _options.PersonId = personId;

    public async Task<ToolCall> Call(string tool, object? arguments = null)
    {
        var args = arguments is null
            ? new Dictionary<string, object?>()
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(arguments))!;
        var result = await Client.CallToolAsync(tool, args, cancellationToken: Ct);
        return new ToolCall(result);
    }

    public async ValueTask DisposeAsync()
    {
        if (Client is not null)
            await Client.DisposeAsync();
        if (_host is not null)
        {
            await _host.StopAsync(CancellationToken.None);
            _host.Dispose();
        }
        await TestDatabase.Remove(_options.Database);
    }
}

internal sealed record ToolCall(CallToolResult Result)
{
    public bool IsError => Result.IsError == true;

    public string Text => string.Concat(Result.Content.OfType<TextContentBlock>().Select(t => t.Text));

    public JsonElement Json => JsonDocument.Parse(Text).RootElement;

    public override string ToString() => $"{(IsError ? "error" : "ok")}: {Text}";
}
