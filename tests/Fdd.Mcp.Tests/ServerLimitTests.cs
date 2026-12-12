using System.Net;
using System.Text;
using Fdd.Core.Domain.People;
using Fdd.Mcp.Hosting;

namespace Fdd.Mcp.Tests;

/// <summary>The team server's limits: requests per person and the size of one request.</summary>
public sealed class ServerLimitTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpTestHost _server = null!;
    private string _ann = null!, _bob = null!;

    public async ValueTask InitializeAsync()
    {
        _server = await HttpTestHost.Start(new Dictionary<string, string?>
        {
            [ServerLimits.RequestsPerMinuteKey] = "5",
            [ServerLimits.MaxRequestKilobytesKey] = "1",
        });
        var project = await _server.AddProject("Shop");
        _ann = await _server.AddPerson(project, "Ann", BuiltInRoles.Developer);
        _bob = await _server.AddPerson(project, "Bob", BuiltInRoles.Developer);
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task A_person_above_the_limit_is_told_to_wait_and_others_carry_on()
    {
        using var ann = _server.Http(_ann);
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await ann.GetAsync("/whoami", Ct)).StatusCode);

        var refused = await ann.GetAsync("/whoami", Ct);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.True(refused.Headers.RetryAfter?.Delta > TimeSpan.Zero, "No Retry-After header.");
        Assert.Contains("at most 5 a minute", await refused.Content.ReadAsStringAsync(Ct));

        using var bob = _server.Http(_bob);
        Assert.Equal(HttpStatusCode.OK, (await bob.GetAsync("/whoami", Ct)).StatusCode);
    }

    [Fact]
    public async Task Requests_without_a_valid_token_do_not_use_up_a_persons_limit()
    {
        using var stranger = _server.Http("fdd_not-a-real-token");
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/whoami", Ct)).StatusCode);

        using var ann = _server.Http(_ann);
        Assert.Equal(HttpStatusCode.OK, (await ann.GetAsync("/whoami", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_request_above_the_size_limit_is_refused_before_sign_in()
    {
        using var ann = _server.Http(_ann);
        var body = new StringContent("{\"x\":\"" + new string('a', 2048) + "\"}", Encoding.UTF8, "application/json");

        var refused = await ann.PostAsync(HttpHost.McpPath, body, Ct);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, refused.StatusCode);
        Assert.Contains("larger than 1 KB", await refused.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData("http://localhost:5080", false)]
    [InlineData("http://127.0.0.1:5080", false)]
    [InlineData("http://[::1]:5080", false)]
    [InlineData("https://0.0.0.0:443", false)]
    [InlineData("https://fdd.example.com", false)]
    [InlineData("http://0.0.0.0:5080", true)]
    [InlineData("http://[::]:5080", true)]
    [InlineData("http://*:5080", true)]
    [InlineData("http://+:80", true)]
    [InlineData("http://192.168.1.20:5080", true)]
    [InlineData("HTTP://fdd.example.com", true)]
    public void Plain_HTTP_that_other_computers_can_reach_is_found(string address, bool exposed) =>
        Assert.Equal(exposed, HttpHost.PlainHttpOnNetwork([address]).Count == 1);

    [Fact]
    public void Without_settings_the_limits_have_safe_defaults()
    {
        var limits = ServerLimits.Read(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());

        Assert.Equal(new ServerLimits.Settings(600, 4096 * 1024L), limits);
    }
}
