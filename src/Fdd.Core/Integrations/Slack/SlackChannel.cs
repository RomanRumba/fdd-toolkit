using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdd.Core.Domain.Integrations;

namespace Fdd.Core.Integrations.Slack;

/// <summary>
/// Sends messages with Slack's Web API (chat.postMessage) using a bot token. A person's notification address is
/// their Slack member id (a direct message) or a channel id. The base URL defaults to https://slack.com/api.
/// </summary>
public sealed class SlackChannel(HttpClient http) : INotificationChannel
{
    public const string DefaultBaseUrl = "https://slack.com/api";

    public string ServiceType => ServiceTypes.Slack;

    public async Task SendAsync(TrackerConnection connection, string address, string text, CancellationToken ct)
    {
        var token = connection.Credentials?.Secret ?? throw new ExternalSyncException("The Slack connection has no bot token.");
        var baseUrl = string.IsNullOrWhiteSpace(connection.BaseUrl) ? DefaultBaseUrl : connection.BaseUrl.TrimEnd('/');

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat.postMessage")
        {
            Content = new StringContent(new JsonObject { ["channel"] = address, ["text"] = text }.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (HttpRequestException e)
        {
            throw new ExternalSyncException($"Slack could not be reached: {e.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ExternalSyncException("Slack did not answer in time.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new ExternalSyncException($"Slack answered {(int)response.StatusCode} {response.ReasonPhrase}.");

            // Slack answers 200 with ok:false on errors such as an unknown channel or a revoked token.
            try
            {
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                if (body.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False)
                {
                    var error = body.RootElement.TryGetProperty("error", out var e) ? e.GetString() : "unknown error";
                    throw new ExternalSyncException($"Slack refused the message: {error}.");
                }
            }
            catch (JsonException)
            {
                throw new ExternalSyncException("Slack's answer was not understood.");
            }
        }
    }
}
