using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fdd.Cli.Commands;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.People.Commands.AddPerson;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Persistence;
using Fdd.Mcp.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdd.Cli.Tests;

/// <summary>`fdd agent run` in team mode: the real team server in memory, the agent's own token, real git.</summary>
public sealed partial class TeamAgentRunnerTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();
    private WebApplication? _server;
    private Guid _projectId, _adminId;

    private string Database => Path.Combine(_bed.DataRoot, "server", "fdd.db");
    private DatabaseSettings Settings => new(DatabaseProvider.Sqlite, Database);
    private string AgentsDirectory => _bed.ProjectDirectory + ".agents";

    [GeneratedRegex("fdd_[A-Za-z0-9_-]{20,}")]
    private static partial Regex TokenPattern();

    public async ValueTask InitializeAsync()
    {
        Assert.Equal(0, await _bed.Run("server", "init", "--db", Database, "--project-name", "Shop", "--preset", "solo"));
        await using (var services = CliServices.For(Settings))
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FddDbContext>();
            _projectId = await db.Projects.Select(p => p.Id).SingleAsync(Ct);
            _adminId = await db.People.Select(p => p.Id).SingleAsync(Ct);
        }

        Directory.CreateDirectory(_bed.ProjectDirectory);
        await GitOk(_bed.ProjectDirectory, "init", "-b", "main");
        await GitOk(_bed.ProjectDirectory, "-c", "user.name=Sam", "-c", "user.email=sam@example.test", "commit", "--allow-empty", "-m", "Start");
        await ReadySetup.Commit(_bed.ProjectDirectory, Ct, "-c", "user.name=Sam", "-c", "user.email=sam@example.test");
    }

    public async ValueTask DisposeAsync()
    {
        if (_server is not null)
        {
            await _server.StopAsync(CancellationToken.None);
            await _server.DisposeAsync();
        }
        SqliteConnection.ClearAllPools();
        CliTestBed.DeleteFolder(AgentsDirectory);
        _bed.Dispose();
    }

    [Fact]
    public async Task The_runner_signs_in_with_the_agents_token_claims_a_job_and_gives_the_session_the_token_without_a_file()
    {
        var agentToken = await AgentWithToken("Builder One", "builder@agents.local");
        var feature = await AcceptedFeature("Export the orders of a month");
        await StartServer();
        _bed.Variables[TeamAgentQueue.TokenVariable] = agentToken;

        AgentSession? seen = null;
        string? mcpConfig = null;
        _bed.AgentSession = async (session, ct) =>
        {
            seen = session;
            mcpConfig = await File.ReadAllTextAsync(session.Command.Single(a => a.EndsWith(".json", StringComparison.Ordinal)), ct);
            return 0;
        };

        var exit = await _bed.Run("agent", "run", "--url", "http://localhost/");

        Assert.True(exit == 0, _bed.Error.ToString() + _bed.Out);
        Assert.Contains("signed in as the agent Builder One", _bed.Out.ToString());
        Assert.NotNull(seen);
        Assert.Contains($"/agent-work {feature}", seen.Command);
        Assert.Equal(agentToken, seen.Environment![TeamAgentQueue.TokenVariable]);
        var fdd = JsonNode.Parse(mcpConfig!)!["mcpServers"]!["fdd"]!;
        Assert.Equal("http://localhost/mcp", fdd["url"]!.GetValue<string>());
        Assert.Equal("Bearer ${FDD_AGENT_TOKEN}", fdd["headers"]!["Authorization"]!.GetValue<string>());
        Assert.DoesNotContain(agentToken, mcpConfig);
        Assert.Equal(await PersonId("builder@agents.local"), await ClaimedBy(feature));
        Assert.Equal(Path.Combine(AgentsDirectory, WorkItem.RefFor(feature).ToLowerInvariant()), seen.WorkingDirectory);
    }

    [Fact]
    public async Task Parallel_workers_never_get_the_same_job()
    {
        var agentToken = await AgentWithToken("Builder One", "builder@agents.local");
        var first = await AcceptedFeature("Export the orders of a month");
        var second = await AcceptedFeature("Print a packing list");
        await StartServer();
        _bed.Variables[TeamAgentQueue.TokenVariable] = agentToken;

        var started = new System.Collections.Concurrent.ConcurrentBag<string>();
        var both = new TaskCompletionSource();
        _bed.AgentSession = async (session, ct) =>
        {
            started.Add(session.Command.Single(a => a.StartsWith("/agent-work ", StringComparison.Ordinal)));
            if (started.Count == 2)
                both.TrySetResult();
            // Each session waits for the other: both jobs are claimed at the same time, so next_job skips the first.
            await both.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            return 0;
        };

        var exit = await _bed.Run("agent", "run", "--url", "http://localhost/", "--jobs", "2", "--parallel", "2");

        Assert.True(exit == 0, _bed.Error.ToString() + _bed.Out);
        Assert.Equivalent(new[] { $"/agent-work {first}", $"/agent-work {second}" }, started.ToArray(), strict: true);
    }

    [Fact]
    public async Task A_token_of_a_human_is_refused_and_nothing_is_claimed()
    {
        var feature = await AcceptedFeature("Export the orders of a month");
        Assert.Equal(0, await _bed.Run("token", "create", "--db", Database, "--email", "sam@example.test"));
        var humanToken = TokenPattern().Match(_bed.Out.ToString()).Value;
        await StartServer();
        _bed.Variables[TeamAgentQueue.TokenVariable] = humanToken;
        _bed.AgentSession = (_, _) => throw new InvalidOperationException("No session should start.");

        Assert.Equal(1, await _bed.Run("agent", "run", "--url", "http://localhost/"));

        Assert.Contains("who is not an agent", _bed.Error.ToString());
        Assert.Null(await ClaimedBy(feature));
    }

    [Fact]
    public async Task Team_mode_needs_the_agents_token_and_never_takes_it_from_the_command_line()
    {
        Assert.Equal(1, await _bed.Run("agent", "run", "--url", "http://localhost/"));
        Assert.Contains("FDD_AGENT_TOKEN", _bed.Error.ToString());

        var agentToken = await AgentWithToken("Builder One", "builder@agents.local");
        await StartServer();
        var file = Path.Combine(_bed.DataRoot, "agent-token.txt");
        await File.WriteAllTextAsync(file, agentToken + Environment.NewLine, Ct);
        _bed.AgentSession = (_, _) => throw new InvalidOperationException("No session should start.");

        Assert.Equal(0, await _bed.Run("agent", "run", "--url", "http://localhost/", "--token-file", file));
        Assert.Contains("no job waits", _bed.Out.ToString());
    }

    [Fact]
    public async Task A_loop_signs_in_each_agent_and_plans_the_vision_over_the_server()
    {
        var one = await AgentWithToken("Agent One", "one@agents.local", "senior-developer");
        var two = await AgentWithToken("Agent Two", "two@agents.local");
        await using (var services = CliServices.For(Settings, _projectId, _adminId))
        {
            async Task Send(ICommand<Result> command)
            {
                await using var scope = services.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, Ct);
                Assert.True(result.IsSuccess, result.ToString());
            }
            await Send(new Fdd.Core.Features.Visions.Commands.SaveVision.SaveVisionCommand("A shop", "Sell.", ["A sale has a total."]));
            await Send(new Fdd.Core.Features.Visions.Commands.ApproveVision.ApproveVisionCommand());
            await Send(new Fdd.Core.Features.Settings.Commands.ChangeSetting.ChangeSettingCommand("agents.add-feature", "true"));
            await Send(new Fdd.Core.Features.Settings.Commands.ChangeSetting.ChangeSettingCommand("agents.complete-feature", "true"));
        }
        await StartServer();
        _bed.Variables[TeamAgentQueue.TokenVariable] = $"{two},{one}";
        AgentSession? seen = null;
        _bed.AgentSession = (session, _) =>
        {
            seen = session;
            return Task.FromResult<int?>(0);
        };

        Assert.Equal(1, await _bed.Run("agent", "loop", "--url", "http://localhost/", "--no-verify"));

        Assert.True(seen is not null, _bed.Out.ToString() + _bed.Error);
        Assert.Contains("/vision-work", seen.Command);
        Assert.Equal(one, seen.Environment![TeamAgentQueue.TokenVariable]); // only this agent has the role to plan
        Assert.Contains("1. A sale has a total. (not checked)", _bed.Out.ToString());
    }

    [Fact]
    public async Task A_hand_off_reads_and_claims_the_approved_features_over_the_server()
    {
        var token = await AgentWithToken("Agent One", "one@agents.local", "senior-developer");
        var feature = await AcceptedFeature("Export the orders of a month");
        var reference = WorkItem.RefFor(feature);
        await StartServer();
        _bed.Variables[TeamAgentQueue.TokenVariable] = token;
        var seen = new List<string>();
        _bed.AgentSession = (session, _) =>
        {
            seen.Add(session.Command.Single(a => a.StartsWith("/agent-work", StringComparison.Ordinal)));
            return Task.FromResult<int?>(0); // ends well, but does nothing
        };
        Assert.Equal(1, await _bed.Run("agent", "hand-off", reference, "--url", "http://localhost/", "--no-verify"));

        Assert.True(seen.Count == 2, _bed.Out.ToString() + _bed.Error);
        Assert.All(seen, s => Assert.Equal($"/agent-work {feature} hand-off", s));
        Assert.Contains("2 sessions failed, so it is left for you", _bed.Out.ToString());
        Assert.Null(await ClaimedBy(feature));

        Assert.Equal(0, await _bed.Run("agent", "hand-off", "--url", "http://localhost/", "--no-verify", "--once")); // all features
        Assert.Equal(2, seen.Count); // the server remembers that it waits for a human
    }

    [Fact]
    public async Task A_hand_off_waits_for_a_server_that_does_not_answer_and_then_goes_on()
    {
        var token = await AgentWithToken("Agent One", "one@agents.local", "senior-developer");
        await AcceptedFeature("Export the orders of a month");
        await StartServer();
        var first = _server!;
        var down = false;
        _bed.HttpHandler = () => new Network(() => down ? null : _server!.GetTestServer());
        _bed.Variables[TeamAgentQueue.TokenVariable] = token;
        var sessions = 0;
        _bed.AgentSession = (_, _) =>
        {
            down = ++sessions == 1;
            return Task.FromResult<int?>(0);
        };
        var waits = 0;
        _bed.Waiter = async (_, _) =>
        {
            if (++waits < 2)
                return;
            await StartServer(); // a new process, which does not know the old connection
            down = false;
        };

        Assert.Equal(0, await _bed.Run("agent", "hand-off", "--url", "http://localhost/", "--no-verify", "--once"));

        Assert.Equal((3, 2), (sessions, waits));
        Assert.Single(_bed.Out.ToString().Split((char)10), l => l.Contains("The team server does not answer"));
        await first.DisposeAsync();
    }

    /// <summary>Sends each request to the server that runs now, or fails when none does.</summary>
    private sealed class Network(Func<TestServer?> server) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            server() is { } running ? new HttpMessageInvoker(running.CreateHandler()).SendAsync(request, cancellationToken)
                : throw new HttpRequestException("No connection could be made.");
    }

    // ---- Helpers ----

    private async Task StartServer()
    {
        _server = HttpHost.Build(["--db", Database], configureHost: b =>
        {
            b.WebHost.UseTestServer();
            b.Logging.ClearProviders();
        });
        await HttpHost.MigrateAsync(_server);
        await _server.StartAsync(Ct);
        _bed.HttpHandler = _server.GetTestServer().CreateHandler;
    }

    private async Task<string> AgentWithToken(string name, string email, string role = "developer")
    {
        Assert.True((await Send(new AddPersonCommand(name, email, [role], null, Agent: true))).IsSuccess);
        Assert.Equal(0, await _bed.Run("token", "create", "--db", Database, "--email", email));
        return TokenPattern().Matches(_bed.Out.ToString()).Last().Value;
    }

    private async Task<Guid> AcceptedFeature(string title)
    {
        var id = (await Send(new CreateFeatureCommand(title, ""))).Value;
        await Send(new SaveDraftCommand(id, $"# {title}"));
        Assert.True((await Send(new SubmitFeatureCommand(id, []))).IsSuccess); // solo: accepted at once
        return id;
    }

    private async Task<TResult> Send<TResult>(ICommand<TResult> command) where TResult : Result, IFailable<TResult>
    {
        await using var services = CliServices.For(Settings, _projectId, _adminId);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, Ct);
    }

    private async Task<T> Read<T>(Func<FddDbContext, Task<T>> read)
    {
        await using var services = CliServices.For(Settings);
        await using var scope = services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<FddDbContext>());
    }

    private Task<Guid> PersonId(string email) => Read(db => db.People.Where(p => p.Email == email).Select(p => p.Id).SingleAsync(Ct));

    private Task<Guid?> ClaimedBy(Guid id) =>
        Read(db => db.WorkItems.Where(w => w.Id == id).Select(w => w.ClaimExpiresAt > DateTime.UtcNow ? w.ClaimedById : null).SingleAsync(Ct));

    private static async Task GitOk(string directory, params string[] args)
    {
        var (code, output) = await Git.Run(directory, args);
        Assert.True(code == 0, $"git {string.Join(' ', args)}: {output}");
    }
}
