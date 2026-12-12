using System.Net;
using System.Text;
using System.Text.Json;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Integrations;
using Fdd.Core.Integrations.AzureDevOps;
using Fdd.Core.Security;

namespace Fdd.Core.Tests.Integrations;

public sealed class AzureDevOpsTrackerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly SyncMapping Mapping = new(
        "Shop Floor", "User Story",
        new SyncFields("System.Title", "Microsoft.VSTS.Common.StackRank", null));

    private static readonly TrackerConnection Connection =
        new("https://dev.azure.com/contoso/", ConnectionAuthType.PersonalAccessToken, new Credentials(null, "pat-123"));

    [Fact]
    public async Task Creating_posts_a_json_patch_to_the_project_and_type_with_the_token()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.OK, """{"id":42,"_links":{"html":{"href":"https://dev.azure.com/contoso/Shop/_workitems/edit/42"}}}""");
        var tracker = new AzureDevOpsTracker(new HttpClient(http));

        var created = await tracker.CreateAsync(Connection, Mapping, new ExternalItem("Calculate the total", null, 3, null), Ct);

        Assert.Equal(("42", "https://dev.azure.com/contoso/Shop/_workitems/edit/42"), (created.Id, created.Url));
        var request = Assert.Single(http.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://dev.azure.com/contoso/Shop%20Floor/_apis/wit/workitems/$User%20Story?api-version=7.1", request.Url);
        Assert.Equal("application/json-patch+json", request.ContentType);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(":pat-123")), request.Authorization);

        var ops = JsonDocument.Parse(request.Body).RootElement.EnumerateArray()
            .Select(o => (o.GetProperty("op").GetString(), o.GetProperty("path").GetString(), o.GetProperty("value").ToString())).ToList();
        Assert.Equal([("add", "/fields/System.Title", "Calculate the total"), ("add", "/fields/Microsoft.VSTS.Common.StackRank", "3")], ops);
    }

    [Fact]
    public async Task A_mapped_state_is_set_in_a_second_step_after_creation()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.OK, """{"id":7}""");
        http.Reply(HttpStatusCode.OK, """{"id":7}""");
        var tracker = new AzureDevOpsTracker(new HttpClient(http));

        await tracker.CreateAsync(Connection, Mapping, new ExternalItem("T", null, null, "Approved"), Ct);

        Assert.Equal(2, http.Requests.Count);
        Assert.DoesNotContain("System.State", http.Requests[0].Body);
        Assert.Equal(HttpMethod.Patch, http.Requests[1].Method);
        Assert.EndsWith("/_apis/wit/workitems/7?api-version=7.1", http.Requests[1].Url);
        Assert.Contains("\"/fields/System.State\"", http.Requests[1].Body);
    }

    [Fact]
    public async Task An_item_deleted_in_azure_devops_is_reported_as_missing()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.NotFound, """{"message":"TF401232: Work item 42 does not exist."}""");
        var tracker = new AzureDevOpsTracker(new HttpClient(http));

        await Assert.ThrowsAsync<ExternalItemMissingException>(() =>
            tracker.UpdateAsync(Connection, Mapping, "42", new ExternalItem("T", null, null, null), Ct));
    }

    [Fact]
    public async Task A_refusal_carries_the_status_and_message_but_never_the_token()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.Unauthorized, """{"message":"Access denied."}""");
        var tracker = new AzureDevOpsTracker(new HttpClient(http));

        var error = await Assert.ThrowsAsync<ExternalSyncException>(() =>
            tracker.UpdateAsync(Connection, Mapping, "42", new ExternalItem("T", null, null, null), Ct));

        Assert.Contains("401", error.Message);
        Assert.Contains("Access denied", error.Message);
        Assert.DoesNotContain("pat-123", error.Message);
    }

    [Fact]
    public async Task Reading_an_item_returns_plain_text_from_its_html_fields()
    {
        var http = new FakeHttp();
        http.Reply(HttpStatusCode.OK, """
            {"id":4711,"fields":{"System.Title":"Refund total wrong","System.State":"Active",
             "System.Description":"<div>Customers &amp; staff complain.</div>",
             "Microsoft.VSTS.TCM.ReproSteps":"<ol><li>Refund an order</li><li>Look at the total</li></ol>"},
             "_links":{"html":{"href":"https://dev.azure.com/contoso/_workitems/edit/4711"}}}
            """);
        var tracker = new AzureDevOpsTracker(new HttpClient(http));

        var issue = await tracker.GetAsync(Connection, "4711", Ct);

        Assert.Equal("https://dev.azure.com/contoso/_apis/wit/workitems/4711?api-version=7.1", http.Requests[0].Url);
        Assert.Equal(("Refund total wrong", "Customers & staff complain.", "Active"), (issue.Title, issue.Description, issue.State));
        Assert.Equal("Refund an order\nLook at the total", issue.ReproSteps);
        Assert.Equal("https://dev.azure.com/contoso/_workitems/edit/4711", issue.Url);
    }

    [Fact]
    public async Task Connections_without_a_token_are_refused_before_any_call()
    {
        var http = new FakeHttp();
        var tracker = new AzureDevOpsTracker(new HttpClient(http));

        await Assert.ThrowsAsync<ExternalSyncException>(() => tracker.CreateAsync(
            Connection with { AuthType = ConnectionAuthType.ApiKey }, Mapping, new ExternalItem("T", null, null, null), Ct));
        Assert.Empty(http.Requests);
    }
}
