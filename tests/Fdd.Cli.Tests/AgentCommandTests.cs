using System.Text.Json.Nodes;
using Fdd.Cli.Commands;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Features.WorkItems.Queries.ListComments;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Cli.Tests;

/// <summary>`fdd agent`: agents in local mode, and the runner, with real git and a stand-in agent session.</summary>
public sealed class AgentCommandTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly CliTestBed _bed = new();
    private DatabaseSettings _database = null!;
    private Guid _projectId, _personId;

    public async ValueTask InitializeAsync()
    {
        Assert.Equal(0, await _bed.Run("init", "--preset", "solo"));
        var args = JsonNode.Parse(await File.ReadAllTextAsync(_bed.McpJsonPath, Ct))!["mcpServers"]!["fdd"]!["args"]!.AsArray()
            .Select(a => a!.GetValue<string>()).ToList();
        _database = new DatabaseSettings(DatabaseProvider.Sqlite, args[args.IndexOf("--db") + 1]);
        _projectId = Guid.Parse(args[args.IndexOf("--project") + 1]);
        _personId = Guid.Parse(args[args.IndexOf("--person") + 1]);

        // A repository with one commit on main; the skills fdd init installed stay untracked.
        await GitOk(_bed.ProjectDirectory, "init", "-b", "main");
        await GitOk(_bed.ProjectDirectory, "-c", "user.name=Sam", "-c", "user.email=sam@example.test", "commit", "--allow-empty", "-m", "Start");
    }

    public ValueTask DisposeAsync()
    {
        CliTestBed.DeleteFolder(AgentsDirectory);
        _bed.Dispose();
        return ValueTask.CompletedTask;
    }

    private string AgentsDirectory => _bed.ProjectDirectory + ".agents";

    [Fact]
    public async Task An_agent_is_added_and_listed()
    {
        Assert.Equal(0, await _bed.Run("agent", "add", "--name", "Builder One"));
        Assert.Contains("builder-one@agents.local", _bed.Out.ToString());

        Assert.Equal(0, await _bed.Run("agent", "list"));
        Assert.Contains("Builder One <builder-one@agents.local>  developer", _bed.Out.ToString());
    }

    [Fact]
    public async Task The_runner_claims_a_job_as_the_agent_and_runs_a_session_in_a_worktree_on_its_own_branch()
    {
        await _bed.Run("agent", "add", "--name", "Builder One");
        var feature = await AcceptedFeature("Export the orders of a month");
        var reference = WorkItem.RefFor(feature).ToLowerInvariant();

        AgentSession? seen = null;
        string? mcpConfig = null;
        _bed.AgentSession = async (session, ct) =>
        {
            seen = session;
            mcpConfig = await File.ReadAllTextAsync(session.Command.Single(a => a.EndsWith(".json", StringComparison.Ordinal)), ct);
            Assert.True(File.Exists(Path.Combine(session.WorkingDirectory, ".claude", "skills", "agent-work", "SKILL.md")));
            await File.WriteAllTextAsync(Path.Combine(session.WorkingDirectory, "analysis.md"), "# Analysis", ct);
            await GitOk(session.WorkingDirectory, "add", "analysis.md");
            await GitOk(session.WorkingDirectory, "-c", "user.name=Agent", "-c", "user.email=a@agents.local", "commit", "-m", $"{reference}: analysis");
            return 0;
        };

        Assert.Equal(0, await _bed.Run("agent", "run", "--agent", "Builder One"));

        Assert.NotNull(seen);
        Assert.Equal(Path.Combine(AgentsDirectory, reference), seen.WorkingDirectory);
        Assert.Equal("claude", seen.Command[0]);
        Assert.Contains($"/agent-work {feature}", seen.Command);
        var agentId = await AgentId();
        Assert.Contains(agentId.ToString(), mcpConfig); // the session acts as the agent, not as the developer
        Assert.DoesNotContain(_personId.ToString(), mcpConfig);

        Assert.False(Directory.Exists(seen.WorkingDirectory)); // a clean worktree is removed
        Assert.Equal("1", (await GitOk(_bed.ProjectDirectory, "rev-list", "--count", $"main..fdd/{reference}")).Trim());
        Assert.Contains($"1 commit(s) on fdd/{reference} for review", _bed.Out.ToString());
        Assert.Equal(agentId, await ClaimedBy(feature));
    }

    [Fact]
    public async Task A_session_that_runs_out_of_time_is_stopped_and_its_job_released_with_a_comment()
    {
        await _bed.Run("agent", "add", "--name", "Builder One");
        var feature = await AcceptedFeature("Export the orders of a month");
        var reference = WorkItem.RefFor(feature).ToLowerInvariant();
        _bed.AgentSession = (_, _) => Task.FromResult<int?>(null);

        Assert.Equal(1, await _bed.Run("agent", "run", "--timeout", "5"));

        Assert.Contains("stopped (time limit)", _bed.Out.ToString());
        Assert.Null(await ClaimedBy(feature));
        Assert.Contains(await Comments(feature), c => c.Contains("ran out of time"));
        // Nothing was committed, so neither the worktree nor the branch is kept.
        Assert.NotEqual(0, (await Git.Run(_bed.ProjectDirectory, "rev-parse", "--verify", "--quiet", $"refs/heads/fdd/{reference}")).ExitCode);
    }

    [Fact]
    public async Task With_no_job_waiting_the_runner_says_so_and_starts_no_session()
    {
        await _bed.Run("agent", "add", "--name", "Builder One");
        _bed.AgentSession = (_, _) => throw new InvalidOperationException("No session should start.");

        Assert.Equal(0, await _bed.Run("agent", "run"));
        Assert.Contains("0 job(s) run", _bed.Out.ToString());
        Assert.Contains("no job waits", _bed.Out.ToString());
    }

    [Fact]
    public async Task The_runner_needs_an_agent_and_a_timeout_shorter_than_a_claim()
    {
        Assert.Equal(2, await _bed.Run("agent", "run"));
        Assert.Contains("no agents in this project", _bed.Error.ToString());

        await _bed.Run("agent", "add", "--name", "Builder One");
        Assert.Equal(2, await _bed.Run("agent", "run", "--timeout", "600"));
        Assert.Contains("shorter than a claim", _bed.Error.ToString());
    }

    [Fact]
    public async Task Other_agent_clis_get_the_server_acting_as_the_agent_each_in_its_own_way()
    {
        await _bed.Run("agent", "add", "--name", "Builder One");
        var feature = await AcceptedFeature("Export the orders of a month");
        var agentId = (await AgentId()).ToString();
        var sessions = new Dictionary<string, (AgentSession Session, string? Config)>();
        _bed.AgentSession = (session, _) =>
        {
            string? config = session.Command[0] switch
            {
                "gemini" => File.ReadAllText(session.Environment!["GEMINI_CLI_SYSTEM_SETTINGS_PATH"]),
                "opencode" => File.ReadAllText(session.Environment!["OPENCODE_CONFIG"]),
                "cursor-agent" => File.ReadAllText(Path.Combine(session.WorkingDirectory, ".cursor", "mcp.json")),
                "copilot" => File.ReadAllText(session.Command.Single(a => a.StartsWith('@'))[1..]),
                _ => null,
            };
            sessions[session.Command[0]] = (session, config);
            return Task.FromResult<int?>(0);
        };

        foreach (var with in new[] { "codex", "gemini", "copilot", "cursor", "opencode" })
            Assert.True(await _bed.Run("agent", "run", "--with", with) == 0, _bed.Error.ToString());

        var codex = sessions["codex"].Session.Command;
        Assert.Equal(["codex", "exec", "--full-auto"], codex.Take(3));
        Assert.Contains(codex, a => a.StartsWith("mcp_servers.fdd.args=[", StringComparison.Ordinal) && a.Contains(agentId));
        Assert.Contains($"for the FDD work item {feature}", codex[^1]);
        foreach (var name in new[] { "gemini", "copilot", "cursor-agent", "opencode" })
        {
            Assert.Contains(agentId, sessions[name].Config); // the session acts as the agent
            Assert.DoesNotContain(_personId.ToString(), sessions[name].Config);
        }
        Assert.Contains("--yolo", sessions["gemini"].Session.Command);
        Assert.Contains("--approve-mcps", sessions["cursor-agent"].Session.Command);
        // The cursor file was the runner's: nothing of it is left for review.
        Assert.NotEqual(0, (await Git.Run(_bed.ProjectDirectory, "rev-parse", "--verify", "--quiet",
            $"refs/heads/fdd/{WorkItem.RefFor(feature).ToLowerInvariant()}")).ExitCode);
        Assert.Contains("not yet tried in a real run", _bed.Out.ToString());
        Assert.Contains("up to 1 job(s), 1 at a time, 60 minutes each", _bed.Out.ToString());
    }

    [Fact]
    public void Only_agents_that_did_a_real_headless_run_are_marked_as_tried() =>
        Assert.Equal(["claude"], AgentProfile.All.Values.Where(p => p.Tried).Select(p => p.Name));

    [Fact]
    public async Task An_unknown_agent_cli_is_refused()
    {
        await _bed.Run("agent", "add", "--name", "Builder One");

        Assert.Equal(2, await _bed.Run("agent", "run", "--with", "notepad"));
        Assert.Contains("Supported: claude, codex, gemini, copilot, cursor, opencode", _bed.Error.ToString());
    }

    [Fact]
    public void A_command_line_is_split_on_spaces_outside_quotes()
    {
        Assert.Equal(["claude", "-p", "/agent-work 42", "--mcp-config", "C:\\a b\\mcp.json"],
            AgentCommand.Tokenize("claude -p \"/agent-work 42\" --mcp-config \"C:\\a b\\mcp.json\""));
    }

    // ---- Helpers ----

    private async Task<Guid> AcceptedFeature(string title)
    {
        await using var services = CliServices.For(_database, _projectId, _personId);
        async Task<TResult> Send<TResult>(ICommand<TResult> command) where TResult : Result, IFailable<TResult>
        {
            await using var scope = services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, Ct);
        }
        var id = (await Send(new CreateFeatureCommand(title, ""))).Value;
        await Send(new SaveDraftCommand(id, $"# {title}"));
        Assert.True((await Send(new SubmitFeatureCommand(id, []))).IsSuccess); // solo: accepted at once
        return id;
    }

    private async Task<T> Read<T>(Func<FddDbContext, Task<T>> read)
    {
        await using var services = CliServices.For(_database);
        await using var scope = services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<FddDbContext>());
    }

    private Task<Guid> AgentId() =>
        Read(db => db.People.Where(p => p.Kind == Fdd.Core.Domain.People.PersonKind.Agent).Select(p => p.Id).SingleAsync(Ct));

    private Task<Guid?> ClaimedBy(Guid id) =>
        Read(db => db.WorkItems.Where(w => w.Id == id).Select(w => w.ClaimExpiresAt > DateTime.UtcNow ? w.ClaimedById : null).SingleAsync(Ct));

    private async Task<List<string>> Comments(Guid id)
    {
        await using var services = CliServices.For(_database, _projectId, _personId);
        await using var scope = services.CreateAsyncScope();
        var list = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new ListCommentsQuery(id), Ct);
        return list.IsSuccess ? list.Value.Select(c => c.Body).ToList() : [];
    }

    private static async Task<string> GitOk(string directory, params string[] args)
    {
        var (code, output) = await Git.Run(directory, args);
        Assert.True(code == 0, $"git {string.Join(' ', args)}: {output}");
        return output;
    }
}
