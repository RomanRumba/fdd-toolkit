using System.Net;
using System.Security.Cryptography;
using Fdd.Core.Integrations;
using Fdd.Core.Security;

namespace Fdd.Core.Tests.Integrations;

internal sealed class FixedKey(byte[]? key) : IEncryptionKeyProvider
{
    public static FixedKey Random() => new(RandomNumberGenerator.GetBytes(32));

    public byte[]? GetKey() => key;
}

/// <summary>Records what the sync sends, and can be told to fail or to report an item as deleted.</summary>
internal sealed class FakeTracker : IExternalTracker
{
    private int _next = 100;

    public string ServiceType => "azure-devops";

    public List<(string Action, string? ExternalId, ExternalItem Item, TrackerConnection Connection)> Calls { get; } = [];

    public Exception? FailWith { get; set; }

    public HashSet<string> Deleted { get; } = [];

    /// <summary>When set, every created item gets this id, as a misbehaving tracker might.</summary>
    public string? FixedId { get; set; }

    public Task<ExternalRef> CreateAsync(TrackerConnection connection, SyncMapping mapping, ExternalItem item, CancellationToken ct)
    {
        if (FailWith is { } e)
            throw e;
        var id = FixedId ?? (_next++).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Calls.Add(("create", id, item, connection));
        return Task.FromResult(new ExternalRef(id, $"https://tracker.test/items/{id}"));
    }

    public Task UpdateAsync(TrackerConnection connection, SyncMapping mapping, string externalId, ExternalItem item, CancellationToken ct)
    {
        if (FailWith is { } e)
            throw e;
        if (Deleted.Contains(externalId))
            throw new ExternalItemMissingException(externalId);
        Calls.Add(("update", externalId, item, connection));
        return Task.CompletedTask;
    }

    /// <summary>Items the tracker holds, by id, for reading.</summary>
    public Dictionary<string, ExternalIssue> Items { get; } = [];

    public Task<ExternalIssue> GetAsync(TrackerConnection connection, string externalId, CancellationToken ct) =>
        Items.TryGetValue(externalId, out var issue)
            ? Task.FromResult(issue)
            : throw new ExternalItemMissingException(externalId);
}

/// <summary>Records the messages sent, and can be told to fail.</summary>
internal sealed class FakeChannel : INotificationChannel
{
    public string ServiceType => "slack";

    public List<(string Address, string Text)> Sent { get; } = [];

    public bool Fail { get; set; }

    public Task SendAsync(TrackerConnection connection, string address, string text, CancellationToken ct)
    {
        if (Fail)
            throw new ExternalSyncException("Slack refused the message: channel_not_found.");
        Sent.Add((address, text));
        return Task.CompletedTask;
    }
}

/// <summary>An HTTP server stand-in: records requests and answers from a queue.</summary>
internal sealed class FakeHttp : HttpMessageHandler
{
    public List<(HttpMethod Method, string Url, string? ContentType, string Body, string? Authorization)> Requests { get; } = [];

    public Queue<HttpResponseMessage> Responses { get; } = new();

    /// <summary>Each request's headers, in the order of <see cref="Requests"/>.</summary>
    public List<Dictionary<string, string>> Headers { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Headers.Add(request.Headers.ToDictionary(h => h.Key, h => string.Join(" ", h.Value), StringComparer.OrdinalIgnoreCase));
        Requests.Add((request.Method, request.RequestUri!.AbsoluteUri, request.Content?.Headers.ContentType?.MediaType,
            request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct), request.Headers.Authorization?.ToString()));
        return Responses.Count > 0 ? Responses.Dequeue() : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"id\":1}") };
    }

    public void Reply(HttpStatusCode status, string body) =>
        Responses.Enqueue(new HttpResponseMessage(status) { Content = new StringContent(body) });
}
