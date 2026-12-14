using System.Net;
using System.Text.Json;
using Fdd.Core.Domain.People;
using ModelContextProtocol;
using ModelContextProtocol.Client;

namespace Fdd.Mcp.Tests;

/// <summary>Team mode: one server over HTTP, several people signed in with their own tokens.</summary>
public sealed class HttpServerTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpTestHost _server = null!;
    private Guid _project;

    public async ValueTask InitializeAsync()
    {
        _server = await HttpTestHost.Start();
        _project = await _server.AddProject("Shop");
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task Health_needs_no_token()
    {
        var response = await _server.Http().GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"ok\"", await response.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("fdd_not-a-real-token")]
    public async Task Without_a_valid_token_the_server_answers_401(string? token)
    {
        using var http = _server.Http(token);

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/whoami", Ct)).StatusCode);
        var mcp = await http.PostAsync("/mcp", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"), Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, mcp.StatusCode);
    }

    [Fact]
    public async Task A_project_set_up_for_another_major_minor_version_is_refused_with_the_fix()
    {
        var token = await _server.AddPerson(_project, "Ann", BuiltInRoles.Developer);
        var current = Fdd.Core.Persistence.Versions.FddVersion.Current;

        var same = _server.Http(token);
        same.DefaultRequestHeaders.Add("X-Fdd-Version", Fdd.Core.Persistence.Versions.FddVersion.MajorMinor(current) + ".99");
        Assert.Equal(HttpStatusCode.OK, (await same.GetAsync("/whoami", Ct)).StatusCode);

        var older = _server.Http(token);
        older.DefaultRequestHeaders.Add("X-Fdd-Version", "0.1.0");
        var response = await older.GetAsync("/whoami", Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("error").GetString();
        Assert.Contains("This project uses FDD Toolkit 0.1.0", error);
        Assert.Contains("run fdd update", error);
    }

    [Fact]
    public async Task Whoami_names_the_person_project_and_roles_of_the_token()
    {
        var token = await _server.AddPerson(_project, "Ann", BuiltInRoles.Developer, BuiltInRoles.Stakeholder);

        var response = await _server.Http(token).GetAsync("/whoami", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
        Assert.Equal("Ann", me.GetProperty("person").GetProperty("name").GetString());
        Assert.Equal("Shop", me.GetProperty("project").GetProperty("name").GetString());
        Assert.Equal(["developer", "stakeholder"], me.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task Each_token_acts_as_its_own_person_so_two_people_share_one_feature()
    {
        var owner = await _server.Client(await _server.AddPerson(_project, "Pat", BuiltInRoles.ProjectOwner));
        var author = await _server.Client(await _server.AddPerson(_project, "Sam", BuiltInRoles.Stakeholder));
        var approver = await _server.Client(await _server.AddPerson(_project, "Alex", BuiltInRoles.Stakeholder));
        Assert.False((await HttpTestHost.Call(owner, "apply_preset", new { preset = "small-team" })).IsError);

        var created = await HttpTestHost.Call(author, "create_feature", new { title = "Gift cards", description = "Pay with a gift card." });
        Assert.False(created.IsError, created.ToString());
        var id = created.Json.GetProperty("id").GetGuid();
        var alex = await Me(approver);
        Assert.NotEqual(await Me(author), alex);

        var submitted = await HttpTestHost.Call(author, "submit_feature", new { workItemId = id, approverPersonIds = new[] { alex } });
        Assert.False(submitted.IsError, submitted.ToString());

        // The author cannot approve on the approver's behalf; the approver can.
        Assert.True((await HttpTestHost.Call(author, "record_decision", new { workItemId = id, decision = "approve" })).IsError);
        var approved = await HttpTestHost.Call(approver, "record_decision", new { workItemId = id, decision = "approve" });
        Assert.False(approved.IsError, approved.ToString());
        Assert.Equal("Accepted", approved.Json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_token_reaches_only_its_own_project()
    {
        var other = await _server.AddProject("Warehouse");
        var shop = await _server.Client(await _server.AddPerson(_project, "Pat", BuiltInRoles.ProjectOwner));
        var warehouse = await _server.Client(await _server.AddPerson(other, "Pat", BuiltInRoles.ProjectOwner));

        Assert.False((await HttpTestHost.Call(shop, "create_feature", new { title = "Gift cards", description = "x" })).IsError);

        var found = await HttpTestHost.Call(warehouse, "search_work_items", new { text = "Gift cards" });
        Assert.False(found.IsError, found.ToString());
        Assert.DoesNotContain("Gift cards", found.Text);
    }

    [Fact]
    public async Task A_revoked_token_is_refused_on_the_next_call()
    {
        var client = await _server.Client(await _server.AddPerson(_project, "Ann", BuiltInRoles.Developer));
        Assert.False((await HttpTestHost.Call(client, "list_people")).IsError);

        await _server.RevokeAll();

        await Assert.ThrowsAnyAsync<Exception>(() => HttpTestHost.Call(client, "list_people"));
    }

    private static async Task<Guid> Me(McpClient client)
    {
        var people = await HttpTestHost.Call(client, "list_people");
        return people.Json.GetProperty("people").EnumerateArray()
            .Single(p => p.GetProperty("isYou").GetBoolean()).GetProperty("id").GetGuid();
    }
}
