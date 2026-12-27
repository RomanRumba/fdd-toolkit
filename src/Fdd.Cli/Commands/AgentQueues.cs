using System.Text.Json;
using Fdd.Core.Abstractions;
using Fdd.Core.Features.HandOff.Commands.LeaveForHuman;
using Fdd.Core.Features.HandOff.Queries.GetHandOff;
using Fdd.Core.Features.People.Queries.ListPeople;
using Fdd.Core.Features.Review.Commands.ReturnToBuild;
using Fdd.Core.Features.Visions.Commands.StartVisionRound;
using Fdd.Core.Features.Visions.Queries.GetVision;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.ReleaseJob;
using Fdd.Core.Features.WorkItems.Queries.FindNextJob;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Fdd.Cli.Commands;

internal sealed record Claimed(Guid WorkItemId, string Title, string Job);

/// <summary>Which jobs a runner takes.</summary>
internal enum JobSource
{
    /// <summary>The project's queue, without the features of a vision (`fdd agent run`).</summary>
    Queue,
    /// <summary>Only features of the approved vision (`fdd agent loop`).</summary>
    Vision,
    /// <summary>Only approved features, each after the ones it builds on (`fdd agent hand-off`).</summary>
    HandOff,
}

/// <summary>
/// Where `fdd agent run` gets its jobs, as the agent: the local database (local mode), or a team server over MCP with
/// the agent's own token (team mode). The runner does the same git and session work for both.
/// </summary>
internal interface IAgentQueue : IAsyncDisposable
{
    string AgentName { get; }

    /// <summary>How long a claim lasts: a session must end before it, or another developer could take the job.</summary>
    TimeSpan ClaimDuration { get; }

    /// <summary>The fdd server as the agent session reaches it: it acts as the agent, never as the developer.</summary>
    McpServerSpec SessionServer { get; }

    /// <summary>Variables the agent session gets, such as the agent's token. Never written to a file.</summary>
    IReadOnlyDictionary<string, string> SessionEnvironment { get; }

    /// <summary>
    /// The next job this agent may do, claimed as the agent; or why there is none. With <paramref name="feature"/>, only a
    /// job on that feature (in a hand-off).
    /// </summary>
    Task<(Claimed? Job, string? Refused)> ClaimNext(IReadOnlySet<Guid> skip, CancellationToken ct, JobSource source = JobSource.Queue, Guid? feature = null);

    Task<(VisionView? Vision, string? Problem)> Vision(CancellationToken ct);

    /// <summary>The approved features that a hand-off can take, or only <paramref name="feature"/> (an id or a ref).</summary>
    Task<(HandOffView? HandOff, string? Problem)> HandOff(string? feature, CancellationToken ct);

    /// <summary>Claims the vision for one round. Returns why not, or null.</summary>
    Task<string?> StartVisionRound(CancellationToken ct);

    /// <summary>Sends reviewed code back to build. Returns why not, or null.</summary>
    Task<string?> ReturnToBuild(Guid workItemId, string reason, CancellationToken ct);

    /// <summary>Leaves the work item for a human, on record. Returns why not, or null.</summary>
    Task<string?> LeaveForHuman(Guid workItemId, string reason, CancellationToken ct);

    Task Release(Guid workItemId, CancellationToken ct);

    Task Comment(Guid workItemId, string text, CancellationToken ct);
}

/// <summary>The team server does not answer now. A loop waits for it.</summary>
internal sealed class QueueUnavailableException(string message, Exception inner) : Exception(message, inner);

/// <summary>Local mode: the project's database, through the same rules as the server, acting as the agent.</summary>
internal sealed class LocalAgentQueue(ServiceProvider asAgent, string agentName, TimeSpan claimDuration, McpServerSpec sessionServer) : IAgentQueue
{
    public string AgentName => agentName;
    public TimeSpan ClaimDuration => claimDuration;
    public McpServerSpec SessionServer => sessionServer;
    public IReadOnlyDictionary<string, string> SessionEnvironment { get; } = new Dictionary<string, string>();

    public static async Task<IReadOnlyList<PersonSummary>> Agents(ServiceProvider services, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var people = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new ListPeopleQuery(), ct);
        return people.People.Where(p => p.IsAgent).ToList();
    }

    public static async Task<TimeSpan> ClaimDurationOf(ServiceProvider services, Guid projectId, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var settings = await scope.ServiceProvider.GetRequiredService<FddDbContext>().Settings
            .Where(s => s.ProjectId == projectId)
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        return ProjectSettings.From(settings).ClaimDuration;
    }

    public async Task<(Claimed? Job, string? Refused)> ClaimNext(IReadOnlySet<Guid> skip, CancellationToken ct, JobSource source = JobSource.Queue, Guid? feature = null)
    {
        await using var scope = asAgent.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
        string? refused = null;
        foreach (var next in (await dispatcher.Query(new FindNextJobQuery(source == JobSource.Vision, source == JobSource.HandOff, feature), ct)).Jobs.Where(j => !skip.Contains(j.WorkItemId)))
        {
            var claimed = await dispatcher.Send(new ClaimJobCommand(next.WorkItemId, next.Job), ct);
            if (claimed.IsSuccess)
                return (new Claimed(next.WorkItemId, next.Title, next.Job), null);
            refused ??= claimed.Error.Message;
        }
        return (null, refused);
    }

    public async Task Release(Guid workItemId, CancellationToken ct) => await Send(new ReleaseJobCommand(workItemId), ct);

    public async Task Comment(Guid workItemId, string text, CancellationToken ct) => await Send(new AddCommentCommand(workItemId, text), ct);

    public async Task<(VisionView? Vision, string? Problem)> Vision(CancellationToken ct)
    {
        await using var scope = asAgent.CreateAsyncScope();
        var vision = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new GetVisionQuery(), ct);
        return vision.IsSuccess ? (vision.Value, null) : (null, vision.Error.Message);
    }

    public async Task<(HandOffView? HandOff, string? Problem)> HandOff(string? feature, CancellationToken ct)
    {
        await using var scope = asAgent.CreateAsyncScope();
        var view = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Query(new GetHandOffQuery(feature), ct);
        return view.IsSuccess ? (view.Value, null) : (null, view.Error.Message);
    }

    public Task<string?> LeaveForHuman(Guid workItemId, string reason, CancellationToken ct) => Send(new LeaveForHumanCommand(workItemId, reason, NeedsAnswer: false), ct);

    public Task<string?> StartVisionRound(CancellationToken ct) => Send(new StartVisionRoundCommand(), ct);

    public Task<string?> ReturnToBuild(Guid workItemId, string reason, CancellationToken ct) => Send(new ReturnToBuildCommand(workItemId, reason), ct);

    /// <summary>The refusal, or null.</summary>
    private async Task<string?> Send<TResult>(ICommand<TResult> command, CancellationToken ct) where TResult : Fdd.Core.Abstractions.Result, IFailable<TResult>
    {
        await using var scope = asAgent.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().Send(command, ct);
        return result.IsSuccess ? null : result.Error!.Message;
    }

    public ValueTask DisposeAsync() => asAgent.DisposeAsync();
}

/// <summary>
/// Team mode: a team server, reached over MCP with the agent's own token. The machine needs no database, only the
/// server's url and the token, so agents can run on any machine that reaches the server.
/// </summary>
internal sealed class TeamAgentQueue : IAgentQueue
{
    /// <summary>The agent's token for the runner and its sessions. A different variable from FDD_TOKEN, the developer's.</summary>
    public const string TokenVariable = "FDD_AGENT_TOKEN";

    private readonly Func<CancellationToken, Task<McpClient>> _connect;
    private McpClient? _client;

    private TeamAgentQueue(McpClient client, Func<CancellationToken, Task<McpClient>> connect, string agentName, TimeSpan claimDuration, McpServerSpec sessionServer)
    {
        _client = client;
        _connect = connect;
        AgentName = agentName;
        ClaimDuration = claimDuration;
        SessionServer = sessionServer;
    }

    public string AgentName { get; }
    public TimeSpan ClaimDuration { get; }
    public McpServerSpec SessionServer { get; }
    public IReadOnlyDictionary<string, string> SessionEnvironment { get; private init; } = new Dictionary<string, string>();

    /// <summary>Signs in to the server with the token and checks that it belongs to an agent. Null and a problem when not.</summary>
    public static async Task<(TeamAgentQueue? Queue, string? Problem)> Connect(
        string serverUrl, string token, CliEnvironment env, CancellationToken ct)
    {
        var endpoint = serverUrl + "/mcp";
        async Task<McpClient> Open(CancellationToken stop)
        {
            var http = env.CreateHttpClient();
            http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            http.DefaultRequestHeaders.Add(McpJsonFile.VersionHeader, Fdd.Core.Persistence.Versions.FddVersion.Current);
            var transport = new HttpClientTransport(new HttpClientTransportOptions
            {
                Endpoint = new Uri(endpoint),
                TransportMode = HttpTransportMode.StreamableHttp,
            }, http, ownsHttpClient: true);
            try
            {
                return await McpClient.CreateAsync(transport, cancellationToken: stop);
            }
            catch
            {
                http.Dispose();
                throw;
            }
        }

        McpClient client;
        try
        {
            client = await Open(ct);
        }
        catch (Exception e) when (e is HttpRequestException or McpException or IOException or InvalidOperationException)
        {
            return (null, $"could not connect to {serverUrl} with the agent's token ({e.Message}). Check the url and the token.");
        }

        try
        {
            var people = await Call(client, "list_people", null, ct);
            if (people.Error is not null)
                return await Fail(client, $"the server refused the token: {people.Error}");
            var me = people.Json!.Value.GetProperty("people").EnumerateArray()
                .FirstOrDefault(p => p.GetProperty("isYou").GetBoolean());
            if (me.ValueKind != JsonValueKind.Object)
                return await Fail(client, "the server did not say whose token this is.");
            var name = me.GetProperty("name").GetString() ?? "agent";
            if (!(me.TryGetProperty("isAgent", out var isAgent) && isAgent.GetBoolean()))
                return await Fail(client,
                    $"the token belongs to {name}, who is not an agent. Agents work with a token of their own: add the agent with add_person (agent: true), then fdd token create on the server.");

            var settings = await Call(client, "get_settings", null, ct);
            var hours = settings.Json?.EnumerateArray()
                .Where(s => s.GetProperty("key").GetString() == Fdd.Core.Settings.SettingKeys.ClaimHours)
                .Select(s => int.TryParse(s.GetProperty("value").GetString(), out var h) ? h : (int?)null)
                .FirstOrDefault();

            // The session reads the token from its environment: no config file holds it.
            var server = new HttpMcpServer(endpoint, TokenVariable,
                new Dictionary<string, string> { [McpJsonFile.VersionHeader] = Fdd.Core.Persistence.Versions.FddVersion.Current });

            return (new TeamAgentQueue(client, Open, name, TimeSpan.FromHours(hours ?? 4), server)
            {
                SessionEnvironment = new Dictionary<string, string> { [TokenVariable] = token },
            }, null);
        }
        catch (Exception e) when (e is HttpRequestException or McpException or IOException)
        {
            return await Fail(client, $"the server at {serverUrl} did not answer ({e.Message}).");
        }
    }

    private static async Task<(TeamAgentQueue?, string?)> Fail(McpClient client, string problem)
    {
        await client.DisposeAsync();
        return (null, problem);
    }

    public async Task<(Claimed? Job, string? Refused)> ClaimNext(IReadOnlySet<Guid> skip, CancellationToken ct, JobSource source = JobSource.Queue, Guid? feature = null)
    {
        var next = await Call("next_job", new Dictionary<string, object?> { ["skip"] = skip.ToArray(), ["vision"] = source == JobSource.Vision, ["handOff"] = source == JobSource.HandOff, ["feature"] = feature }, ct);
        if (next.Error is not null)
            return (null, next.Error);
        var json = next.Json!.Value;
        if (!json.TryGetProperty("workItemId", out var id))
            return (null, null);
        return (new Claimed(id.GetGuid(), json.GetProperty("title").GetString() ?? "", json.GetProperty("job").GetString() ?? ""), null);
    }

    public async Task Release(Guid workItemId, CancellationToken ct) =>
        await Call("release_job", new Dictionary<string, object?> { ["workItemId"] = workItemId }, ct);

    public async Task Comment(Guid workItemId, string text, CancellationToken ct) =>
        await Call("add_comment", new Dictionary<string, object?> { ["workItemId"] = workItemId, ["body"] = text }, ct);

    private static readonly JsonSerializerOptions ToolJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public async Task<(VisionView? Vision, string? Problem)> Vision(CancellationToken ct)
    {
        var vision = await Call("get_vision", null, ct);
        return (vision.Json?.Deserialize<VisionView>(ToolJson), vision.Error);
    }

    public async Task<(HandOffView? HandOff, string? Problem)> HandOff(string? feature, CancellationToken ct)
    {
        var view = await Call("get_hand_off", new Dictionary<string, object?> { ["feature"] = feature }, ct);
        return (view.Json?.Deserialize<HandOffView>(ToolJson), view.Error);
    }

    public async Task<string?> LeaveForHuman(Guid workItemId, string reason, CancellationToken ct) =>
        (await Call("leave_for_human", new Dictionary<string, object?> { ["workItemId"] = workItemId, ["reason"] = reason, ["needsAnswer"] = false }, ct)).Error;

    public async Task<string?> StartVisionRound(CancellationToken ct) => (await Call("start_vision_round", null, ct)).Error;

    public async Task<string?> ReturnToBuild(Guid workItemId, string reason, CancellationToken ct) =>
        (await Call("return_to_build", new Dictionary<string, object?> { ["workItemId"] = workItemId, ["reason"] = reason }, ct)).Error;

    /// <summary>
    /// Calls a tool. A server that restarted does not know this connection, so a failed call is done once more on a new one.
    /// A repeated claim gives the agent its own claim back; at worst a comment is there twice.
    /// </summary>
    private async Task<(JsonElement? Json, string? Error)> Call(string tool, IReadOnlyDictionary<string, object?>? arguments, CancellationToken ct)
    {
        for (var retry = false; ; retry = true)
        {
            try
            {
                _client ??= await _connect(ct);
                return await Call(_client, tool, arguments, ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested
                && e is HttpRequestException or McpException or IOException or InvalidOperationException or OperationCanceledException or ObjectDisposedException)
            {
                if (_client is { } broken)
                {
                    _client = null;
                    try
                    {
                        await broken.DisposeAsync();
                    }
                    catch (Exception)
                    {
                        // The connection is gone already.
                    }
                }
                if (retry)
                    throw new QueueUnavailableException($"The team server does not answer ({e.Message}).", e);
            }
        }
    }

    /// <summary>Calls a tool: its JSON result, or the server's refusal.</summary>
    private static async Task<(JsonElement? Json, string? Error)> Call(
        McpClient client, string tool, IReadOnlyDictionary<string, object?>? arguments, CancellationToken ct)
    {
        var result = await client.CallToolAsync(tool, arguments, cancellationToken: ct);
        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));
        if (result.IsError == true)
            return (null, text);
        return (JsonDocument.Parse(text).RootElement.Clone(), null);
    }

    public ValueTask DisposeAsync() => _client?.DisposeAsync() ?? ValueTask.CompletedTask;
}
