using System.Net;
using System.Text.Json;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Integrations;
using Fdd.Core.Integrations.GitHub;
using Fdd.Core.Security;

namespace Fdd.Core.Tests.Integrations;

public sealed class GitHubTrackerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly SyncMapping Mapping = new(
        "contoso/shop", "feature",
        new SyncFields("title", "priority:", "body"),
        new Dictionary<Fdd.Core.Domain.WorkItems.WorkItemStatus, string>());

    private static readonly TrackerConnection Connection =
        new("https://api.github.com/", ConnectionAuthType.PersonalAccessToken, new Credentials(null, "ghp_123"));

    private static GitHubTracker Tracker(FakeHttp http) => new(new HttpClient(http));

    [Fact]
    public async Task Creating_posts_an_issue_with_the_type_and_priority_labels_and_the_token()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.Created, """{"number":42,"html_url":"https://github.com/contoso/shop/issues/42"}""");

        var created = await Tracker(http).CreateAsync(Connection, Mapping, new ExternalItem("Gift cards", "Pay with one.", 2, null), Ct);

        Assert.Equal(("contoso/shop#42", "https://github.com/contoso/shop/issues/42"), (created.Id, created.Url));
        var request = Assert.Single(http.Requests);
        Assert.Equal((HttpMethod.Post, "https://api.github.com/repos/contoso/shop/issues"), (request.Method, request.Url));
        Assert.Equal("Bearer ghp_123", request.Authorization);
        var body = JsonDocument.Parse(request.Body).RootElement;
        Assert.Equal("Gift cards", body.GetProperty("title").GetString());
        Assert.Equal("Pay with one.", body.GetProperty("body").GetString());
        Assert.Equal(["feature", "priority:2"], body.GetProperty("labels").EnumerateArray().Select(l => l.GetString()));

        var headers = Assert.Single(http.Headers);
        Assert.StartsWith("fdd-toolkit", headers["User-Agent"]); // GitHub refuses requests without one
        Assert.Equal("2022-11-28", headers["X-GitHub-Api-Version"]);
        Assert.Equal("application/vnd.github+json", headers["Accept"]);
    }

    [Fact]
    public async Task A_closed_state_is_set_in_a_second_step_with_its_reason()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.Created, """{"number":7}""");
        http.Reply(HttpStatusCode.OK, """{"number":7,"labels":[{"name":"feature"}]}""");

        await Tracker(http).CreateAsync(Connection, Mapping, new ExternalItem("T", null, null, "closed:not_planned"), Ct);

        Assert.Equal(2, http.Requests.Count);
        Assert.Equal((HttpMethod.Patch, "https://api.github.com/repos/contoso/shop/issues/7"), (http.Requests[1].Method, http.Requests[1].Url));
        var body = JsonDocument.Parse(http.Requests[1].Body).RootElement;
        Assert.Equal(("closed", "not_planned"), (body.GetProperty("state").GetString(), body.GetProperty("state_reason").GetString()));
    }

    [Fact]
    public async Task Updating_replaces_only_the_toolkits_priority_label_and_keeps_labels_people_added()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.OK, """{"number":42,"labels":[{"name":"feature"},{"name":"priority:5"},{"name":"needs-design"}]}""");
        http.Reply(HttpStatusCode.OK, "[]");
        http.Reply(HttpStatusCode.OK, "[]");

        await Tracker(http).UpdateAsync(Connection, Mapping, "contoso/shop#42", new ExternalItem("Gift cards", null, 1, "open"), Ct);

        Assert.Equal(
            [(HttpMethod.Patch, "https://api.github.com/repos/contoso/shop/issues/42"),
             (HttpMethod.Delete, "https://api.github.com/repos/contoso/shop/issues/42/labels/priority%3A5"),
             (HttpMethod.Post, "https://api.github.com/repos/contoso/shop/issues/42/labels")],
            http.Requests.Select(r => (r.Method, r.Url)));
        Assert.Equal("open", JsonDocument.Parse(http.Requests[0].Body).RootElement.GetProperty("state").GetString());
        Assert.Equal(["priority:1"], JsonDocument.Parse(http.Requests[2].Body).RootElement.GetProperty("labels").EnumerateArray().Select(l => l.GetString()));
        Assert.DoesNotContain(http.Requests, r => r.Url.Contains("needs-design"));
    }

    [Fact]
    public async Task Nothing_more_is_sent_when_the_labels_are_already_right()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.OK, """{"number":42,"labels":[{"name":"feature"},{"name":"priority:1"}]}""");

        await Tracker(http).UpdateAsync(Connection, Mapping, "contoso/shop#42", new ExternalItem("Gift cards", null, 1, null), Ct);

        Assert.Single(http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task A_deleted_or_unknown_issue_is_reported_as_missing(HttpStatusCode status)
    {
        var http = new FakeHttp();
        http.Reply(status, """{"message":"Not Found"}""");

        await Assert.ThrowsAsync<ExternalItemMissingException>(() =>
            Tracker(http).UpdateAsync(Connection, Mapping, "contoso/shop#42", new ExternalItem("T", null, null, null), Ct));
    }

    [Fact]
    public async Task A_refusal_carries_githubs_message_and_never_the_token()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.Forbidden, """{"message":"Resource not accessible by personal access token"}""");

        var error = await Assert.ThrowsAsync<ExternalSyncException>(() =>
            Tracker(http).CreateAsync(Connection, Mapping, new ExternalItem("T", null, null, null), Ct));

        Assert.Contains("403", error.Message);
        Assert.Contains("Resource not accessible", error.Message);
        Assert.DoesNotContain("ghp_123", error.Message);
    }

    [Fact]
    public async Task An_issue_is_read_by_its_reference_or_its_link()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.OK, """{"number":9,"title":"Refund total wrong","body":"1. Refund an order","state":"open","html_url":"https://github.com/contoso/shop/issues/9"}""");

        var issue = await Tracker(http).GetAsync(Connection, "https://github.com/contoso/shop/issues/9", Ct);

        Assert.Equal("https://api.github.com/repos/contoso/shop/issues/9", Assert.Single(http.Requests).Url);
        Assert.Equal(("contoso/shop#9", "Refund total wrong", "1. Refund an order", "open"), (issue.Id, issue.Title, issue.Description, issue.State));
    }

    [Theory]
    [InlineData("contoso/shop#12", "contoso/shop", 12)]
    [InlineData(" contoso/shop.api#3 ", "contoso/shop.api", 3)]
    [InlineData("https://github.com/contoso/shop/issues/77", "contoso/shop", 77)]
    public void Issue_references_are_read(string reference, string repository, int number) =>
        Assert.Equal((repository, number), GitHubTracker.Issue(reference));

    [Theory]
    [InlineData("12")]
    [InlineData("contoso#12")]
    [InlineData("contoso/shop#abc")]
    [InlineData("../etc/passwd#1")]
    public void Anything_else_is_refused_before_a_request(string reference) =>
        Assert.Throws<ExternalSyncException>(() => GitHubTracker.Issue(reference));
}
