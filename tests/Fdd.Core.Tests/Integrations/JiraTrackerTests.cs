using System.Net;
using System.Text;
using System.Text.Json;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Integrations;
using Fdd.Core.Integrations.Jira;
using Fdd.Core.Security;

namespace Fdd.Core.Tests.Integrations;

public sealed class JiraTrackerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly SyncMapping Mapping = new("SHOP", "Story", new SyncFields("summary", "customfield_10050", "description"));

    /// <summary>Jira Cloud: the account's email and an API token.</summary>
    private static readonly TrackerConnection Cloud =
        new("https://contoso.atlassian.net/", ConnectionAuthType.UsernamePassword, new Credentials("pat@contoso.test", "api-token-123"));

    private static JiraTracker Tracker(FakeHttp http) => new(new HttpClient(http));

    private static string Status(string name) =>
        JsonSerializer.Serialize(new { fields = new { status = new { name } } });

    [Fact]
    public async Task Creating_posts_the_issue_to_the_project_and_type_with_cloud_sign_in()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.Created, """{"id":"10001","key":"SHOP-42","self":"https://contoso.atlassian.net/rest/api/2/issue/10001"}""");

        var created = await Tracker(http).CreateAsync(Cloud, Mapping, new ExternalItem("Gift cards", "Pay with one.", 2, null), Ct);

        Assert.Equal(("SHOP-42", "https://contoso.atlassian.net/browse/SHOP-42"), (created.Id, created.Url));
        var request = Assert.Single(http.Requests);
        Assert.Equal((HttpMethod.Post, "https://contoso.atlassian.net/rest/api/2/issue"), (request.Method, request.Url));
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("pat@contoso.test:api-token-123")), request.Authorization);
        var fields = JsonDocument.Parse(request.Body).RootElement.GetProperty("fields");
        Assert.Equal("SHOP", fields.GetProperty("project").GetProperty("key").GetString());
        Assert.Equal("Story", fields.GetProperty("issuetype").GetProperty("name").GetString());
        Assert.Equal(("Gift cards", "Pay with one.", 2),
            (fields.GetProperty("summary").GetString(), fields.GetProperty("description").GetString(), fields.GetProperty("customfield_10050").GetInt32()));
    }

    [Fact]
    public async Task A_data_center_personal_access_token_is_sent_as_a_bearer_token()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.Created, """{"key":"SHOP-1"}""");
        var dataCenter = new TrackerConnection("https://jira.contoso.test", ConnectionAuthType.PersonalAccessToken, new Credentials(null, "pat-xyz"));

        await Tracker(http).CreateAsync(dataCenter, Mapping, new ExternalItem("T", null, null, null), Ct);

        Assert.Equal("Bearer pat-xyz", Assert.Single(http.Requests).Authorization);
    }

    [Fact]
    public async Task A_status_is_reached_through_the_transition_that_leads_there()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.NoContent, "");
        http.Reply(HttpStatusCode.OK, Status("To Do"));
        http.Reply(HttpStatusCode.OK, """{"transitions":[{"id":"11","name":"Start","to":{"name":"In Progress"}},{"id":"31","name":"Finish","to":{"name":"Done"}}]}""");
        http.Reply(HttpStatusCode.NoContent, "");

        await Tracker(http).UpdateAsync(Cloud, Mapping, "SHOP-42", new ExternalItem("Gift cards", null, 1, "done"), Ct);

        Assert.Equal(
            [(HttpMethod.Put, "https://contoso.atlassian.net/rest/api/2/issue/SHOP-42"),
             (HttpMethod.Get, "https://contoso.atlassian.net/rest/api/2/issue/SHOP-42?fields=status"),
             (HttpMethod.Get, "https://contoso.atlassian.net/rest/api/2/issue/SHOP-42/transitions"),
             (HttpMethod.Post, "https://contoso.atlassian.net/rest/api/2/issue/SHOP-42/transitions")],
            http.Requests.Select(r => (r.Method, r.Url)));
        Assert.Equal("31", JsonDocument.Parse(http.Requests[3].Body).RootElement.GetProperty("transition").GetProperty("id").GetString());
    }

    [Fact]
    public async Task No_transition_is_made_when_the_issue_is_already_in_the_status()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.NoContent, "");
        http.Reply(HttpStatusCode.OK, Status("In Progress"));

        await Tracker(http).UpdateAsync(Cloud, Mapping, "SHOP-42", new ExternalItem("Gift cards", null, null, "In Progress"), Ct);

        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task A_status_the_workflow_cannot_reach_names_the_ones_it_can()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.NoContent, "");
        http.Reply(HttpStatusCode.OK, Status("To Do"));
        http.Reply(HttpStatusCode.OK, """{"transitions":[{"id":"11","name":"Start","to":{"name":"In Progress"}}]}""");

        var error = await Assert.ThrowsAsync<ExternalSyncException>(() =>
            Tracker(http).UpdateAsync(Cloud, Mapping, "SHOP-42", new ExternalItem("T", null, null, "Released"), Ct));

        Assert.Contains("no transition", error.Message);
        Assert.Contains("\"Released\"", error.Message);
        Assert.Contains("Reachable now: In Progress", error.Message);
    }

    [Fact]
    public async Task A_deleted_issue_is_reported_as_missing()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.NotFound, """{"errorMessages":["Issue does not exist or you do not have permission to see it."]}""");

        await Assert.ThrowsAsync<ExternalItemMissingException>(() =>
            Tracker(http).UpdateAsync(Cloud, Mapping, "SHOP-42", new ExternalItem("T", null, null, null), Ct));
    }

    [Fact]
    public async Task A_refusal_carries_jiras_messages_and_never_the_token()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.BadRequest, """{"errorMessages":[],"errors":{"customfield_10050":"Field 'customfield_10050' cannot be set."}}""");

        var error = await Assert.ThrowsAsync<ExternalSyncException>(() =>
            Tracker(http).CreateAsync(Cloud, Mapping, new ExternalItem("T", null, 3, null), Ct));

        Assert.Contains("400", error.Message);
        Assert.Contains("customfield_10050: Field 'customfield_10050' cannot be set.", error.Message);
        Assert.DoesNotContain("api-token-123", error.Message);
    }

    [Fact]
    public async Task An_issue_is_read_by_its_key_or_its_link()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.OK, """{"key":"SHOP-9","fields":{"summary":"Refund total wrong","description":"1. Refund an order","status":{"name":"To Do"}}}""");

        var issue = await Tracker(http).GetAsync(Cloud, "https://contoso.atlassian.net/browse/shop-9", Ct);

        Assert.Equal("https://contoso.atlassian.net/rest/api/2/issue/SHOP-9?fields=summary,description,status", Assert.Single(http.Requests).Url);
        Assert.Equal(("SHOP-9", "Refund total wrong", "1. Refund an order", "To Do", "https://contoso.atlassian.net/browse/SHOP-9"),
            (issue.Id, issue.Title, issue.Description, issue.State, issue.Url));
    }

    [Theory]
    [InlineData("SHOP-12", "SHOP-12")]
    [InlineData(" shop-12 ", "SHOP-12")]
    [InlineData("https://contoso.atlassian.net/browse/OPS_2-7", "OPS_2-7")]
    [InlineData("https://jira.contoso.test/browse/SHOP-12?focusedCommentId=1", "SHOP-12")]
    public void Issue_keys_are_read(string reference, string key) => Assert.Equal(key, JiraTracker.Key(reference));

    [Theory]
    [InlineData("12")]
    [InlineData("SHOP")]
    [InlineData("SHOP-12/../../admin")]
    [InlineData("https://contoso.atlassian.net/projects/SHOP")]
    public void Anything_else_is_refused_before_a_request(string reference) =>
        Assert.Throws<ExternalSyncException>(() => JiraTracker.Key(reference));
}
