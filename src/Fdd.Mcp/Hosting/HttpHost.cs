using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Mcp.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;

namespace Fdd.Mcp.Hosting;

/// <summary>
/// Team mode: one central server, reached over HTTP by everyone's agent. It owns the database, the encryption key
/// and the connections; people sign in with personal access tokens (see <see cref="TokenAuthentication"/>).
/// Endpoints: <c>/mcp</c> (MCP, streamable HTTP, stateless), <c>/whoami</c> (who a token signs in) and <c>/health</c>.
/// Serve HTTPS with a certificate (ASPNETCORE_URLS and Kestrel__Certificates__Default__*): tokens travel in a header.
/// Plain HTTP that other computers can reach is logged as a warning at every start.
/// </summary>
internal static class HttpHost
{
    public const string McpPath = "/mcp";
    public const string DefaultUrl = "http://localhost:5080";

    public static async Task<int> Run(string[] args)
    {
        try
        {
            var app = Build(args);
            await MigrateAsync(app);
            await app.StartAsync();

            // The addresses Kestrel really listens on, after the configuration is applied.
            var addresses = app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>()
                .Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()?.Addresses.ToList() ?? [];
            app.Logger.LogServing(string.Join(", ", addresses));
            if (PlainHttpOnNetwork(addresses) is { Count: > 0 } exposed)
                app.Logger.LogPlainHttp(string.Join(", ", exposed));

            await app.WaitForShutdownAsync();
            return 0;
        }
        catch (FddConfigurationException e)
        {
            await Console.Error.WriteLineAsync(e.Message);
            return 2;
        }
    }

    /// <summary>
    /// The addresses other computers can reach over plain HTTP. Tokens travel in a header, so on these anyone on the
    /// network can read them. Plain HTTP on this computer only (localhost) is fine, for example for a first try.
    /// </summary>
    internal static IReadOnlyList<string> PlainHttpOnNetwork(IEnumerable<string> addresses) =>
        addresses.Where(a =>
        {
            if (!a.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                return false;
            var host = a["http://".Length..].Split('/')[0];
            host = host.StartsWith('[') ? host[..(host.IndexOf(']') + 1)] : host.Split(':')[0];
            var loopback = host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || (System.Net.IPAddress.TryParse(host.Trim('[', ']'), out var ip) && System.Net.IPAddress.IsLoopback(ip));
            return !loopback; // 0.0.0.0, [::], *, + and real addresses are all reachable from the network
        }).ToList();

    /// <summary>The configured app, not started. Tests pass their own database and hosting setup.</summary>
    public static WebApplication Build(string[] args, Action<DbContextOptionsBuilder>? configureDb = null,
        Action<WebApplicationBuilder>? configureHost = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            // As a Windows service the working folder is System32; read appsettings.json from next to the server.
            ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
        });
        // Report start and stop to the Windows service manager or systemd; nothing changes when run in a terminal.
        builder.Host.UseWindowsService(o => o.ServiceName = "fdd");
        builder.Host.UseSystemd();
        // Requests and SQL at Information would bury what matters; appsettings or Logging__LogLevel__* can still raise them.
        builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        if (string.IsNullOrEmpty(builder.Configuration["urls"]) && string.IsNullOrEmpty(builder.Configuration["ASPNETCORE_URLS"]))
            builder.WebHost.UseUrls(DefaultUrl);
        configureHost?.Invoke(builder);

        var (database, problem) = DatabaseFrom(builder.Configuration);
        if (configureDb is null && database is null)
            throw new FddConfigurationException([problem!]);

        builder.Services.AddSingleton(new ServeOptions(database ?? new DatabaseSettings(DatabaseProvider.Sqlite, ":memory:")));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, SignedInUser>();
        builder.Services
            .AddAuthentication(TokenAuthentication.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TokenAuthentication>(TokenAuthentication.SchemeName, null);
        builder.Services.AddAuthorization();
        var limits = ServerLimits.Read(builder.Configuration);
        builder.Services.AddServerLimits(limits);
        builder.Services
            .AddFddMcpCore(configureDb ?? (db => db.UseFddDatabase(database!)))
            .WithHttpTransport(o => o.Stateless = true);

        var app = builder.Build();
        app.UseRequestSizeLimit(limits);
        app.UseVersionCheck();
        app.UseAuthentication();
        app.UseRateLimiter(); // after sign-in, so requests count per person
        app.UseAuthorization();
        app.MapMcp(McpPath).RequireAuthorization();
        app.MapGet("/whoami", WhoAmI).RequireAuthorization();
        app.MapGet("/health", () => Results.Ok(new { status = "ok", server = McpServerSetup.ServerName, version = McpServerSetup.ServerVersion }));
        return app;
    }

    public static Task MigrateAsync(WebApplication app) =>
        McpServerSetup.MigrateAsync(app.Services, app.Services.GetRequiredService<ServeOptions>().Database, CancellationToken.None);

    /// <summary>--db (then Fdd:Database, then FDD_DB) and --db-provider (then Fdd:DatabaseProvider, then FDD_DB_PROVIDER).</summary>
    private static (DatabaseSettings? Database, string? Problem) DatabaseFrom(IConfiguration config)
    {
        string? First(params string[] keys) => keys.Select(k => config[k]).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        return FddDatabase.Parse(First("db-provider", "Fdd:DatabaseProvider", "FDD_DB_PROVIDER"), First("db", "Fdd:Database", "FDD_DB"));
    }

    private static async Task<IResult> WhoAmI(ICurrentUser user, FddDbContext db, CancellationToken ct)
    {
        var person = await db.People.AsNoTracking().SingleAsync(p => p.Id == user.PersonId, ct);
        var project = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == user.ProjectId, ct);
        var roles = RoleLookup.For(db, user.PersonId, user.ProjectId).Order().ToList();
        return Results.Ok(new
        {
            person = new { id = person.Id, name = person.Name, email = person.Email },
            project = new { id = project.Id, name = project.Name },
            roles,
            server = new { name = McpServerSetup.ServerName, version = McpServerSetup.ServerVersion },
        });
    }
}

internal sealed record ServeOptions(DatabaseSettings Database);

internal static partial class HttpHostLog
{
    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Information,
        Message = "fdd team server listening on {Urls} (MCP at " + HttpHost.McpPath + ")")]
    public static partial void LogServing(this Microsoft.Extensions.Logging.ILogger logger, string urls);

    [Microsoft.Extensions.Logging.LoggerMessage(Level = Microsoft.Extensions.Logging.LogLevel.Warning,
        Message = "Plain HTTP on {Urls}: tokens travel unencrypted, and anyone on the network can read them. " +
                  "Use HTTPS (see docs/team-server.md, step 6), or listen on localhost only.")]
    public static partial void LogPlainHttp(this Microsoft.Extensions.Logging.ILogger logger, string urls);
}
