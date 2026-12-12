using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fdd.Core.Domain.Integrations;

namespace Fdd.Core.Integrations.Jira;

/// <summary>
/// Creates and updates Jira issues through REST API version 2, which Jira Cloud and Jira Data Center both offer and
/// which takes the description as plain text. The base URL is the site, e.g. https://contoso.atlassian.net.
/// Sign-in: on Cloud, the account's email and an API token (auth "password"); on Data Center, a personal access
/// token (auth "pat"). The mapping says:
/// - project: the project key, e.g. "SHOP"; workItemType: the issue type, e.g. "Story";
/// - fields.title: "summary"; fields.description: "description", or left out;
/// - fields.priority: a number field for the order, e.g. "customfield_10050", or left out (Jira's own Priority field
///   takes names such as High, not numbers);
/// - states: the names of Jira statuses, e.g. "In Progress". A status is reached through the workflow's transitions.
/// An issue's id here is its key, e.g. "SHOP-123".
/// </summary>
public sealed partial class JiraTracker(HttpClient http) : IExternalTracker
{
    public string ServiceType => ServiceTypes.Jira;

    public async Task<ExternalRef> CreateAsync(TrackerConnection connection, SyncMapping mapping, ExternalItem item, CancellationToken ct)
    {
        var fields = Fields(mapping, item);
        fields["project"] = new JsonObject { ["key"] = mapping.Project.Trim() };
        fields["issuetype"] = new JsonObject { ["name"] = mapping.WorkItemType.Trim() };

        using var response = await Send(HttpMethod.Post, connection, "rest/api/2/issue", new JsonObject { ["fields"] = fields }, ct);
        await EnsureSuccess(response, externalId: null, ct);
        var key = (await Read(response, ct)).GetProperty("key").GetString()!;

        // New issues start in the workflow's first status; move it to the mapped one in a second step.
        if (!string.IsNullOrWhiteSpace(item.State))
            await MoveTo(connection, key, item.State, ct);
        return new ExternalRef(key, Browse(connection, key));
    }

    public async Task UpdateAsync(TrackerConnection connection, SyncMapping mapping, string externalId, ExternalItem item, CancellationToken ct)
    {
        var key = Key(externalId);
        using (var response = await Send(HttpMethod.Put, connection, $"rest/api/2/issue/{key}", new JsonObject { ["fields"] = Fields(mapping, item) }, ct))
            await EnsureSuccess(response, key, ct);
        if (!string.IsNullOrWhiteSpace(item.State))
            await MoveTo(connection, key, item.State, ct);
    }

    public async Task<ExternalIssue> GetAsync(TrackerConnection connection, string externalId, CancellationToken ct)
    {
        var key = Key(externalId);
        using var response = await Send(HttpMethod.Get, connection, $"rest/api/2/issue/{key}?fields=summary,description,status", null, ct);
        await EnsureSuccess(response, key, ct);
        var fields = (await Read(response, ct)).GetProperty("fields");
        string? Text(string name) => fields.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        var status = fields.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.Object && s.TryGetProperty("name", out var n) ? n.GetString() : null;
        return new ExternalIssue(key, Text("summary") ?? key, Text("description"), null, status, Browse(connection, key));
    }

    /// <summary>The key, e.g. "SHOP-123", from a key or a link to the issue; anything else is refused before a request.</summary>
    internal static string Key(string externalId)
    {
        var match = IssueKey().Match(externalId.Trim());
        if (!match.Success)
            throw new ExternalSyncException($"A Jira issue is named by its key, e.g. \"SHOP-123\", not \"{externalId}\".");
        return match.Groups["key"].Value.ToUpperInvariant();
    }

    /// <summary>The whole text is a key, or a link with /browse/KEY (and maybe a query or fragment after it).</summary>
    [GeneratedRegex(@"^(?<key>[A-Za-z][A-Za-z0-9_]*-\d+)$|^https?://[^\s]+/browse/(?<key>[A-Za-z][A-Za-z0-9_]*-\d+)(?:[?#].*)?$")]
    private static partial Regex IssueKey();

    private static JsonObject Fields(SyncMapping mapping, ExternalItem item)
    {
        var fields = new JsonObject { [mapping.Fields.Title] = item.Title };
        if (mapping.Fields.Description is { Length: > 0 } descriptionField && item.Description is { } description)
            fields[descriptionField] = description;
        if (mapping.Fields.Priority is { Length: > 0 } priorityField && item.Priority is { } priority)
            fields[priorityField] = priority;
        return fields;
    }

    /// <summary>
    /// Moves the issue to a status through the transition that leads there. Nothing is sent when it is already there.
    /// </summary>
    private async Task MoveTo(TrackerConnection connection, string key, string status, CancellationToken ct)
    {
        using (var current = await Send(HttpMethod.Get, connection, $"rest/api/2/issue/{key}?fields=status", null, ct))
        {
            await EnsureSuccess(current, key, ct);
            var now = (await Read(current, ct)).GetProperty("fields").GetProperty("status").GetProperty("name").GetString();
            if (string.Equals(now, status, StringComparison.OrdinalIgnoreCase))
                return;
        }

        string? transitionId = null;
        var available = new List<string>();
        using (var transitions = await Send(HttpMethod.Get, connection, $"rest/api/2/issue/{key}/transitions", null, ct))
        {
            await EnsureSuccess(transitions, key, ct);
            foreach (var t in (await Read(transitions, ct)).GetProperty("transitions").EnumerateArray())
            {
                var to = t.TryGetProperty("to", out var target) && target.TryGetProperty("name", out var name) ? name.GetString() : null;
                available.Add(to ?? t.GetProperty("name").GetString() ?? "?");
                if (transitionId is null && string.Equals(to, status, StringComparison.OrdinalIgnoreCase))
                    transitionId = t.GetProperty("id").GetString();
            }
        }
        if (transitionId is null)
            throw new ExternalSyncException($"Jira's workflow has no transition from where {key} is to \"{status}\". " +
                $"Reachable now: {(available.Count == 0 ? "none" : string.Join(", ", available))}. Fix the mapping's states.");

        using var moved = await Send(HttpMethod.Post, connection, $"rest/api/2/issue/{key}/transitions",
            new JsonObject { ["transition"] = new JsonObject { ["id"] = transitionId } }, ct);
        await EnsureSuccess(moved, key, ct);
    }

    private static string Browse(TrackerConnection connection, string key) => $"{connection.BaseUrl.TrimEnd('/')}/browse/{key}";

    private async Task<HttpResponseMessage> Send(HttpMethod method, TrackerConnection connection, string path, JsonObject? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, $"{connection.BaseUrl.TrimEnd('/')}/{path}");
        if (body is not null)
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        request.Headers.Authorization = Authorization(connection);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (HttpRequestException e)
        {
            throw new ExternalSyncException($"Jira could not be reached: {e.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ExternalSyncException("Jira did not answer in time.");
        }
    }

    private static AuthenticationHeaderValue Authorization(TrackerConnection connection)
    {
        var credentials = connection.Credentials ?? throw new ExternalSyncException("The connection has no credentials.");
        return connection.AuthType switch
        {
            // Jira Cloud: the account's email and an API token.
            ConnectionAuthType.UsernamePassword => new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credentials.Username}:{credentials.Secret}"))),
            // Jira Data Center: a personal access token.
            ConnectionAuthType.PersonalAccessToken => new AuthenticationHeaderValue("Bearer", credentials.Secret),
            _ => throw new ExternalSyncException(
                $"Jira connections use an email and API token (Cloud) or a personal access token (Data Center), not {connection.AuthType}."),
        };
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return document.RootElement.Clone();
    }

    private static async Task EnsureSuccess(HttpResponseMessage response, string? externalId, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
            return;
        if (externalId is not null && response.StatusCode == HttpStatusCode.NotFound)
            throw new ExternalItemMissingException(externalId);

        // Jira explains a refusal as {"errorMessages":[...], "errors":{"field":"message"}}.
        var details = new List<string>();
        try
        {
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (body.RootElement.TryGetProperty("errorMessages", out var messages) && messages.ValueKind == JsonValueKind.Array)
                details.AddRange(messages.EnumerateArray().Select(m => m.GetString()).OfType<string>());
            if (body.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
                details.AddRange(errors.EnumerateObject().Select(e => $"{e.Name}: {e.Value.GetString()}"));
        }
        catch (JsonException)
        {
            // Not JSON (for example a sign-in page); the status says enough.
        }
        var detail = details.Count > 0 ? ": " + string.Join("; ", details) : "";
        throw new ExternalSyncException($"Jira answered {(int)response.StatusCode} {response.ReasonPhrase}{detail}");
    }
}
