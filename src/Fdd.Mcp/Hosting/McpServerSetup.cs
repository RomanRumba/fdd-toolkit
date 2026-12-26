using Fdd.Core.Persistence.Versions;
using Fdd.Core;
using Fdd.Core.Abstractions;
using Fdd.Core.Persistence;
using Fdd.Mcp.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Fdd.Mcp.Hosting;

/// <summary>The wiring shared by the stdio host, the HTTP host and the tests; only the transport and the caller differ.</summary>
internal static class McpServerSetup
{
    public const string ServerName = "fdd";
    /// <summary>The package version, set once in Directory.Build.props.</summary>
    public static string ServerVersion { get; } =
        typeof(McpServerSetup).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion.Split('+')[0] ?? "unknown";

    private const string Instructions =
        """
        FDD Toolkit: the shared record of features, approvals and settings for this project.
        Writing: during FDD work, write in ASD-STE100 Simplified Technical English. This applies to your replies and to
        all text you store through these tools (features, analyses, designs, reviews, bug reports, comments). Use short
        sentences, one instruction or fact in each, active voice and approved words. Keep the names of tools, commands,
        files and code as they are.
        Keep replies short: tell the user what changed, what waits for them and what they must decide. Do not repeat
        tool results, do not recap what the user said, and do not list options they did not ask for. Use a table or a
        short list in place of paragraphs where you can.
        Next step: end every reply in FDD work with the next step, on its own last line, as the exact command to run,
        for example "Next: /design FDD-1a2b3c4d" (use the work item's ref or id; in an agent that starts skills in
        another way, name the skill as that agent starts it). When the next step is the user's
        decision, ask one short question and give the command for each answer. When your client lets you offer the
        next step as a button or a suggested reply, offer it there too. When nothing is left to do, say so. An agent
        that works alone (/agent-work) skips this.
        Session start: when you answer the first message of a conversation, call session_start first, once, whatever the
        message asks. Tell the user in a few lines what is waiting for them (only the lists that are not empty, each
        item with the command to run, as the session-start skill says), or in one line that nothing is waiting. Then
        answer the message. Do not call it again unless the user asks what is waiting. A subagent (or a fresh session) with a given task
        skips this, and so does an agent that works alone (/agent-work).
        Automatic analysis: session_start names features in analyzeNow, and a tool result about one feature has analyzeNow:
        true, when an approved feature must be analyzed now. Nobody has to ask for it: tell the user in one line, answer
        their message, and follow the section "Automatic start" of the analyze skill, in a subagent. The user can also run
        /analyze and /criticize at any time. A subagent, and an agent that works alone, ignores analyzeNow.
        Every tool acts as the person this server knows you as; list_people shows who that is (isYou)
        and gives the ids needed to name approvers, by person or by role. When that person is an agent (isAgent), no
        human is in the conversation: follow the agent-work skill. The agents.*
        settings say which steps agents may do; adding features and confirming completion are off by default.
        The server enforces the rules (roles, allowed status changes, approvals). Every refusal says why:
        - When it is about the input (a missing or wrong argument, text too long, an unknown value), correct the
          input and call again.
        - When a rule was not met (a role, a status, an approval, a stale version), tell the user and do not retry
          the same call. For a stale version, read the item again first.
        Results are compact; ask get_work_item for a summary of one item.
        """;

    /// <summary>Local mode: every call acts as the one configured person.</summary>
    public static IMcpServerBuilder AddFddMcpServer(
        this IServiceCollection services, FddServerOptions options, Action<DbContextOptionsBuilder>? configureDb = null)
    {
        services.AddSingleton(options);
        services.AddScoped<ICurrentUser, LocalUser>();
        return services.AddFddMcpCore(configureDb ?? (db => db.UseFddDatabase(options.Database)));
    }

    /// <summary>The server without a caller; the host registers <see cref="ICurrentUser"/>.</summary>
    public static IMcpServerBuilder AddFddMcpCore(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDb)
    {
        services.AddFddCore(configureDb);
        services.AddHostedService<Worker.OutboxWorker>();

        return services
            .AddMcpServer(o =>
            {
                o.ServerInfo = new Implementation { Name = ServerName, Version = ServerVersion };
                o.ServerInstructions = Instructions;
            })
            .WithRequestFilters(filters => filters.AddCallToolFilter(ToolErrorFilter.Apply))
            .WithToolsFromAssembly(typeof(McpServerSetup).Assembly);
    }

    /// <summary>
    /// Creates a SQLite file's folder, then applies any pending migrations (SQL Server: creates the database too),
    /// after a copy of an existing SQLite file. Refuses a database that a newer toolkit changed.
    /// </summary>
    public static async Task MigrateAsync(IServiceProvider services, DatabaseSettings database, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        var now = (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        UpgradeResult result;
        try
        {
            result = await FddSchema.UpgradeAsync(db, database, now, ct);
        }
        catch (FddSchemaTooNewException e)
        {
            throw new FddConfigurationException([e.Message]);
        }
        if (result.Backup is not null)
            await Console.Error.WriteLineAsync($"fdd-mcp: copied the database to {result.Backup} before upgrading it.");
    }

    /// <summary>
    /// Applies migrations (in local mode this server is the only one that does) and checks the configured
    /// project and person exist, so a misconfigured server fails at start with a clear message.
    /// </summary>
    public static async Task PrepareDatabase(IServiceProvider services, CancellationToken ct)
    {
        var options = services.GetRequiredService<FddServerOptions>();
        await MigrateAsync(services, options.Database, ct);

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
        var problems = new List<string>();
        if (!await db.Projects.AnyAsync(p => p.Id == options.ProjectId, ct))
            problems.Add($"Project {options.ProjectId} does not exist in {FddDatabase.Describe(options.Database)}.");
        if (!await db.PersonRoles.AnyAsync(pr => pr.PersonId == options.PersonId && pr.ProjectId == options.ProjectId, ct))
            problems.Add($"Person {options.PersonId} holds no role in project {options.ProjectId}.");
        if (problems.Count > 0)
            throw new FddConfigurationException(problems);
    }
}
