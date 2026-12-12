using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdd.Core.Domain.Integrations;

namespace Fdd.Core.Integrations.AzureDevOps;

/// <summary>
/// Creates and updates work items in Azure DevOps through its REST API (JSON Patch on /_apis/wit/workitems).
/// The base URL is the organization, e.g. https://dev.azure.com/contoso; the project comes from the mapping.
/// </summary>
public sealed class AzureDevOpsTracker(HttpClient http) : IExternalTracker
{
    private const string ApiVersion = "7.1";
    private const string StateField = "System.State";

    public string ServiceType => ServiceTypes.AzureDevOps;

    public async Task<ExternalRef> CreateAsync(TrackerConnection connection, SyncMapping mapping, ExternalItem item, CancellationToken ct)
    {
        var url = $"{connection.BaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(mapping.Project)}/_apis/wit/workitems/" +
                  $"${Uri.EscapeDataString(mapping.WorkItemType)}?api-version={ApiVersion}";
        using var response = await Send(HttpMethod.Post, url, connection, Patch(mapping, item, includeState: false), ct);
        await EnsureSuccess(response, externalId: null, ct);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var id = body.RootElement.GetProperty("id").GetRawText();
        var link = body.RootElement.TryGetProperty("_links", out var links)
            && links.TryGetProperty("html", out var html) && html.TryGetProperty("href", out var href)
            ? href.GetString()
            : null;

        // New items start in the type's initial state; move it to the mapped state in a second step.
        if (StateFor(mapping, item) is not null)
            await UpdateAsync(connection, mapping, id, item, ct);
        return new ExternalRef(id, link);
    }

    public async Task UpdateAsync(TrackerConnection connection, SyncMapping mapping, string externalId, ExternalItem item, CancellationToken ct)
    {
        var url = $"{connection.BaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(mapping.Project)}/_apis/wit/workitems/" +
                  $"{Uri.EscapeDataString(externalId)}?api-version={ApiVersion}";
        using var response = await Send(HttpMethod.Patch, url, connection, Patch(mapping, item, includeState: true), ct);
        await EnsureSuccess(response, externalId, ct);
    }

    public async Task<ExternalIssue> GetAsync(TrackerConnection connection, string externalId, CancellationToken ct)
    {
        var url = $"{connection.BaseUrl.TrimEnd('/')}/_apis/wit/workitems/{Uri.EscapeDataString(externalId)}?api-version={ApiVersion}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = Authorization(connection);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (HttpRequestException e)
        {
            throw new ExternalSyncException($"Azure DevOps could not be reached: {e.Message}");
        }

        using (response)
        {
            await EnsureSuccess(response, externalId, ct);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var fields = body.RootElement.GetProperty("fields");
            string? Field(string name) => fields.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            var link = body.RootElement.TryGetProperty("_links", out var links)
                && links.TryGetProperty("html", out var html) && html.TryGetProperty("href", out var href)
                ? href.GetString()
                : null;
            return new ExternalIssue(
                externalId,
                Field("System.Title") ?? $"Item {externalId}",
                PlainText(Field("System.Description")),
                PlainText(Field("Microsoft.VSTS.TCM.ReproSteps")),
                Field("System.State"),
                link);
        }
    }

    /// <summary>Azure DevOps keeps rich text as HTML; the agent gets readable text.</summary>
    private static string? PlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return null;
        var text = System.Text.RegularExpressions.Regex.Replace(html, @"<\s*(br|/p|/div|/li)\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");
        text = WebUtility.HtmlDecode(text);
        return System.Text.RegularExpressions.Regex.Replace(text, @"\n{3,}", "\n\n").Trim();
    }

    private static JsonArray Patch(SyncMapping mapping, ExternalItem item, bool includeState)
    {
        var ops = new JsonArray { Op(mapping.Fields.Title, item.Title) };
        if (mapping.Fields.Priority is { } priorityField && item.Priority is { } priority)
            ops.Add(Op(priorityField, priority));
        if (mapping.Fields.Description is { } descriptionField && item.Description is { } description)
            ops.Add(Op(descriptionField, description));
        if (includeState && StateFor(mapping, item) is { } state)
            ops.Add(Op(StateField, state));
        return ops;
    }

    private static string? StateFor(SyncMapping mapping, ExternalItem item) => item.State;

    private static JsonObject Op(string field, JsonNode? value) =>
        new() { ["op"] = "add", ["path"] = $"/fields/{field}", ["value"] = value };

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, TrackerConnection connection, JsonArray patch, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url)
        {
            Content = new StringContent(patch.ToJsonString(), Encoding.UTF8, "application/json-patch+json"),
        };
        request.Headers.Authorization = Authorization(connection);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (HttpRequestException e)
        {
            throw new ExternalSyncException($"Azure DevOps could not be reached: {e.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ExternalSyncException("Azure DevOps did not answer in time.");
        }
    }

    private static AuthenticationHeaderValue Authorization(TrackerConnection connection)
    {
        var credentials = connection.Credentials ?? throw new ExternalSyncException("The connection has no credentials.");
        var pair = connection.AuthType switch
        {
            ConnectionAuthType.PersonalAccessToken => $":{credentials.Secret}",
            ConnectionAuthType.UsernamePassword => $"{credentials.Username}:{credentials.Secret}",
            _ => throw new ExternalSyncException($"Azure DevOps connections use a personal access token, not {connection.AuthType}."),
        };
        return new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(pair)));
    }

    private static async Task EnsureSuccess(HttpResponseMessage response, string? externalId, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
            return;
        if (response.StatusCode == HttpStatusCode.NotFound && externalId is not null)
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
            // Not JSON (for example a sign-in page); the status says enough.
        }
        throw new ExternalSyncException($"Azure DevOps answered {(int)response.StatusCode} {response.ReasonPhrase}{detail}");
    }
}
