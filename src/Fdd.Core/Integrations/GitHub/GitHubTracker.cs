using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdd.Core.Domain.Integrations;

namespace Fdd.Core.Integrations.GitHub;

/// <summary>
/// Creates and updates GitHub issues through the REST API. The base URL is the API: https://api.github.com, or
/// https://github.example.com/api/v3 for GitHub Enterprise Server. The mapping says:
/// - project: the repository, "owner/repo";
/// - workItemType: a label every synced issue gets, e.g. "feature" (the label is created by GitHub when missing);
/// - fields.title: "title" (GitHub's own field); fields.description: "body", or left out;
/// - fields.priority: a label prefix, e.g. "priority:" gives the label "priority:2"; left out, no priority label;
/// - states: "open", "closed", "closed:completed" or "closed:not_planned".
/// An issue's id here is "owner/repo#number", since numbers are unique only within one repository. Labels that people
/// add on GitHub are kept: the toolkit only adds its type label and replaces its own priority label.
/// </summary>
public sealed class GitHubTracker(HttpClient http) : IExternalTracker
{
    private const string ApiVersion = "2022-11-28";

    public string ServiceType => ServiceTypes.GitHub;

    public async Task<ExternalRef> CreateAsync(TrackerConnection connection, SyncMapping mapping, ExternalItem item, CancellationToken ct)
    {
        var repo = Repository(mapping.Project);
        var labels = new JsonArray { mapping.WorkItemType };
        if (PriorityLabel(mapping, item) is { } priority)
            labels.Add(priority);
        var body = new JsonObject { ["title"] = item.Title, ["labels"] = labels };
        if (mapping.Fields.Description is not null && item.Description is { } description)
            body["body"] = description;

        using var response = await Send(HttpMethod.Post, connection, $"repos/{repo}/issues", body, ct);
        await EnsureSuccess(response, externalId: null, ct);
        var created = await Read(response, ct);
        var id = $"{repo}#{created.GetProperty("number").GetInt32().ToString(CultureInfo.InvariantCulture)}";

        // New issues are open; close it in a second step when the mapped state says so.
        if (State(item.State) is { State: "closed" })
            await UpdateAsync(connection, mapping, id, item, ct);
        return new ExternalRef(id, created.TryGetProperty("html_url", out var url) ? url.GetString() : null);
    }

    public async Task UpdateAsync(TrackerConnection connection, SyncMapping mapping, string externalId, ExternalItem item, CancellationToken ct)
    {
        var (repo, number) = Issue(externalId);
        var body = new JsonObject { ["title"] = item.Title };
        if (mapping.Fields.Description is not null && item.Description is { } description)
            body["body"] = description;
        if (State(item.State) is { } state)
        {
            body["state"] = state.State;
            if (state.Reason is not null)
                body["state_reason"] = state.Reason;
        }

        using var response = await Send(HttpMethod.Patch, connection, $"repos/{repo}/issues/{number}", body, ct);
        await EnsureSuccess(response, externalId, ct);
        var issue = await Read(response, ct);

        // Labels are changed one by one, so labels people added on GitHub stay.
        var current = issue.TryGetProperty("labels", out var list)
            ? list.EnumerateArray().Select(l => l.GetProperty("name").GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : [];
        var wanted = new List<string> { mapping.WorkItemType };
        if (PriorityLabel(mapping, item) is { } priority)
            wanted.Add(priority);
        if (mapping.Fields.Priority is { Length: > 0 } prefix)
        {
            foreach (var stale in current.Where(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !wanted.Contains(l, StringComparer.OrdinalIgnoreCase)))
            {
                using var removed = await Send(HttpMethod.Delete, connection, $"repos/{repo}/issues/{number}/labels/{Uri.EscapeDataString(stale)}", null, ct);
                if (removed.StatusCode != HttpStatusCode.NotFound)
                    await EnsureSuccess(removed, externalId, ct);
            }
        }
        var missing = wanted.Where(l => !current.Contains(l)).ToList();
        if (missing.Count > 0)
        {
            using var added = await Send(HttpMethod.Post, connection, $"repos/{repo}/issues/{number}/labels",
                new JsonObject { ["labels"] = new JsonArray(missing.Select(l => (JsonNode?)JsonValue.Create(l)).ToArray()) }, ct);
            await EnsureSuccess(added, externalId, ct);
        }
    }

    public async Task<ExternalIssue> GetAsync(TrackerConnection connection, string externalId, CancellationToken ct)
    {
        var (repo, number) = Issue(externalId);
        using var response = await Send(HttpMethod.Get, connection, $"repos/{repo}/issues/{number}", null, ct);
        await EnsureSuccess(response, externalId, ct);
        var issue = await Read(response, ct);
        string? Text(string name) => issue.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return new ExternalIssue(
            $"{repo}#{number}",
            Text("title") ?? $"Issue {number}",
            Text("body"),     // GitHub has no separate repro steps; they are in the body, in Markdown
            null,
            Text("state"),
            Text("html_url"));
    }

    /// <summary>"owner/repo", checked, as it goes into the URL.</summary>
    internal static string Repository(string project)
    {
        var parts = project.Trim().Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || parts.Any(p => p.Length == 0 || p.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))))
            throw new ExternalSyncException($"The mapping's project must be a GitHub repository, \"owner/repo\", not \"{project}\".");
        return $"{parts[0]}/{parts[1]}";
    }

    /// <summary>"owner/repo#123", or "owner/repo/issues/123" from a link, split into the repository and the number.</summary>
    internal static (string Repository, int Number) Issue(string externalId)
    {
        var text = externalId.Trim();
        var cut = text.LastIndexOf('#') is var hash and > 0 ? hash : text.LastIndexOf("/issues/", StringComparison.OrdinalIgnoreCase);
        var tail = cut < 0 ? "" : text[(text[cut] == '#' ? cut + 1 : cut + "/issues/".Length)..];
        if (cut < 0 || !int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            throw new ExternalSyncException($"A GitHub issue is named \"owner/repo#123\", not \"{externalId}\".");
        var head = text[..cut];
        var repo = head.Contains("github", StringComparison.OrdinalIgnoreCase) && head.Contains("://", StringComparison.Ordinal)
            ? string.Join('/', new Uri(head).AbsolutePath.Trim('/').Split('/')[^2..])
            : head;
        return (Repository(repo), number);
    }

    private static string? PriorityLabel(SyncMapping mapping, ExternalItem item) =>
        mapping.Fields.Priority is { Length: > 0 } prefix && item.Priority is { } priority
            ? prefix + priority.ToString(CultureInfo.InvariantCulture)
            : null;

    /// <summary>"open", "closed", "closed:completed" or "closed:not_planned"; anything else is not sent.</summary>
    private static (string State, string? Reason)? State(string? mapped) => mapped?.Trim().ToLowerInvariant() switch
    {
        "open" => ("open", null),
        "closed" => ("closed", null),
        "closed:completed" => ("closed", "completed"),
        "closed:not_planned" or "closed:not-planned" => ("closed", "not_planned"),
        _ => null,
    };

    private async Task<HttpResponseMessage> Send(HttpMethod method, TrackerConnection connection, string path, JsonObject? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, $"{connection.BaseUrl.TrimEnd('/')}/{path}");
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(connection));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", ApiVersion);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("fdd-toolkit", "1")); // GitHub refuses requests without one
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (HttpRequestException e)
        {
            throw new ExternalSyncException($"GitHub could not be reached: {e.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ExternalSyncException("GitHub did not answer in time.");
        }
    }

    private static string Token(TrackerConnection connection) => connection.AuthType switch
    {
        ConnectionAuthType.PersonalAccessToken or ConnectionAuthType.ApiKey when connection.Credentials is { } c => c.Secret,
        _ when connection.Credentials is null => throw new ExternalSyncException("The connection has no credentials."),
        _ => throw new ExternalSyncException($"GitHub connections use a personal access token, not {connection.AuthType}."),
    };

    private static async Task<JsonElement> Read(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.Clone();
    }

    private static async Task EnsureSuccess(HttpResponseMessage response, string? externalId, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
            return;
        // 404: no such issue (or no access to it); 410: the issue was deleted.
        if (externalId is not null && response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            throw new ExternalItemMissingException(externalId);

        var detail = "";
        try
        {
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (body.RootElement.TryGetProperty("message", out var message))
                detail = ": " + message.GetString();
        }
        catch (JsonException)
        {
            // Not JSON; the status says enough.
        }
        throw new ExternalSyncException($"GitHub answered {(int)response.StatusCode} {response.ReasonPhrase}{detail}");
    }
}
