using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.People;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Fdd.Mcp.Tests;

/// <summary>
/// One team server, two projects. Someone holding every role in project A calls every tool with project B's ids and
/// names. Nothing of B may come back, and nothing of B may change. A control run by B's own owner shows the same
/// arguments do reach the tools' logic, so the refusals are real checks and not just bad input.
/// </summary>
public sealed class ProjectIsolationTests : IAsyncLifetime
{
    /// <summary>In all of B's content, never in any argument: if it shows up in A's results, B leaked.</summary>
    private const string Marker = "quagga";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _share = Path.Combine(Path.GetTempPath(), "fdd-isolation", Guid.NewGuid().ToString("N"));
    private HttpTestHost _server = null!;
    private McpClient _a = null!, _b = null!;
    private Guid _projectB, _feature, _bug, _class, _entry, _attachment, _connection, _person, _comment, _featureSet;

    public async ValueTask InitializeAsync()
    {
        _server = await HttpTestHost.Start();
        var projectA = await _server.AddProject("Alpha");
        _projectB = await _server.AddProject("Bravo");
        var all = BuiltInRoles.All.Select(r => r.Name).ToArray();
        _a = await _server.Client(await _server.AddPerson(projectA, "Ann", all));
        _b = await _server.Client(await _server.AddPerson(_projectB, "Bob", all));
        await SeedProjectB();
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        if (Directory.Exists(_share))
            Directory.Delete(_share, recursive: true);
    }

    [Fact]
    public async Task Nothing_of_another_project_is_read_or_changed_through_any_tool()
    {
        var before = await FingerprintOfB();

        var sweep = await Sweep(_a);

        Assert.True(sweep.Leaks.Count == 0, "Project B leaked into A's results:\n" + string.Join("\n", sweep.Leaks));
        var after = await FingerprintOfB();
        Assert.True(before == after, "Project B changed through A's calls:\n" + Difference(before, after) + "\nSucceeded: " + string.Join(", ", sweep.Succeeded));
    }

    [Fact]
    public async Task The_same_arguments_reach_the_tools_in_their_own_project()
    {
        var control = await Sweep(_b);

        // B's owner gets real work done with the same arguments, so A's refusals above came from the project checks.
        Assert.True(control.Succeeded.Distinct().Count() >= 30,
            $"Only {control.Succeeded.Distinct().Count()} tools succeeded for B's own owner: {string.Join(", ", control.Succeeded.Distinct())}");
    }

    private async Task SeedProjectB()
    {
        await Ok(_b, "apply_preset", new { preset = "solo" });
        await Ok(_b, "import_domain_model", new { mermaid = "classDiagram\n  class Order {\n    +Guid Id\n  }\n  class OrderLine\n  Order --> OrderLine" });
        _class = await _server.Db(db => db.ClassProfiles.Where(c => c.ProjectId == _projectB && c.Name == "Order").Select(c => c.Id).SingleAsync());
        await Ok(_b, "add_class_entry", new { classId = _class, kind = "decision", text = "A quagga rule.", reason = "The quagga reason." });
        _entry = await _server.Db(db => db.ClassDecisions.Where(e => e.ClassProfileId == _class).Select(e => e.Id).SingleAsync());

        _feature = (await Ok(_b, "create_feature", new { title = "Quagga gift cards", description = "The quagga secret." })).GetProperty("id").GetGuid();
        await Ok(_b, "save_draft", new { workItemId = _feature, content = "# Quagga gift cards\n\nThe quagga plan." });
        await Ok(_b, "add_comment", new { workItemId = _feature, body = "A quagga comment." });
        _comment = await _server.Db(db => db.WorkItemComments.Where(c => c.WorkItemId == _feature).Select(c => c.Id).FirstAsync());
        var bob = await _server.Db(db => db.People.Where(p => p.Name == "Bob").Select(p => p.Id).SingleAsync());
        await Ok(_b, "submit_feature", new { workItemId = _feature }); // solo: accepted without an approval
        await Ok(_b, "claim_job", new { workItemId = _feature });
        _bug = (await Ok(_b, "report_bug", new { title = "Quagga refunds are wrong", summary = "The quagga total.", report = "# Quagga\n1. Refund.", severity = "minor" })).GetProperty("id").GetGuid();

        // People are shared across the server (one person per email, as tokens are per person): a name is identity,
        // not project data, so it carries no marker. Whether A can change it under B is what the fingerprint checks.
        await Ok(_b, "add_person", new { name = "Quentin Bravo", email = "q@b.test", roles = new[] { "stakeholder" }, notificationAddress = "UBRAVO" });
        _person = await _server.Db(db => db.People.Where(p => p.Email == "q@b.test").Select(p => p.Id).SingleAsync());

        Directory.CreateDirectory(_share);
        _connection = await _server.Db(async db =>
        {
            var share = new ExternalConnection(_projectB, "b-share", ServiceTypes.FileShare, _share, ConnectionAuthType.None, "");
            db.ExternalConnections.Add(share);
            await db.SaveChangesAsync(Ct);
            return share.Id;
        });
        await Ok(_b, "add_attachment", new { workItemId = _feature, fileName = "screen.png", description = "A quagga screenshot." });
        _attachment = await _server.Db(db => db.Attachments.Where(a => a.WorkItemId == _feature).Select(a => a.Id).SingleAsync());

        await Ok(_b, "record_code_sync", new { commit = new string('b', 40), branch = "quagga", summary = "The quagga start." });

        _featureSet = (await Ok(_b, "create_feature_set", new { name = "Selling quagga gifts", subjectArea = "Quagga sales" })).GetProperty("featureSetId").GetGuid();
        await Ok(_b, "plan_feature_set", new { featureSetId = _featureSet, chiefProgrammerId = bob, plannedFinish = "2027-01" });
        await Ok(_b, "place_features", new { featureSetId = _featureSet, workItemIds = new[] { _feature } });
    }

    private sealed record SweepResult(List<string> Leaks, List<string> Succeeded);

    /// <summary>Every tool, twice per B work item: with only the required arguments, and with all of them.</summary>
    private async Task<SweepResult> Sweep(McpClient client)
    {
        var result = new SweepResult([], []);
        var tools = await client.ListToolsAsync(cancellationToken: Ct);
        foreach (var workItem in new[] { _feature, _bug })
        foreach (var tool in tools.OrderBy(t => t.Name))
        foreach (var full in new[] { false, true })
        {
            var args = Arguments(tool.ProtocolTool.InputSchema, workItem, full);
            string text;
            bool error;
            try
            {
                var call = new ToolCall(await client.CallToolAsync(tool.Name, args, cancellationToken: Ct));
                (text, error) = (call.Text, call.IsError);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                (text, error) = (e.Message, true);
            }
            if (text.Contains(Marker, StringComparison.OrdinalIgnoreCase))
                result.Leaks.Add($"{tool.Name}({JsonSerializer.Serialize(args)}): {Excerpt(text)}");
            if (!error)
                result.Succeeded.Add(tool.Name);
        }
        return result;
    }

    private Dictionary<string, object?> Arguments(JsonElement schema, Guid workItem, bool full)
    {
        var required = schema.TryGetProperty("required", out var r) ? r.EnumerateArray().Select(x => x.GetString()!).ToHashSet() : [];
        var args = new Dictionary<string, object?>();
        if (!schema.TryGetProperty("properties", out var properties))
            return args;
        foreach (var p in properties.EnumerateObject())
        {
            if (full || required.Contains(p.Name))
                args[p.Name] = Value(p.Name, p.Value, workItem);
        }
        return args;
    }

    private JsonNode? Value(string name, JsonElement schema, Guid workItem)
    {
        if (schema.TryGetProperty("enum", out var choices))
            return JsonValue.Create(choices.EnumerateArray().First(c => c.ValueKind == JsonValueKind.String).GetString());
        var type = TypeOf(schema);
        var key = name.ToLowerInvariant();
        return type switch
        {
            "array" => new JsonArray(Value(name, schema.TryGetProperty("items", out var items) ? items : default, workItem)),
            "object" => schema.TryGetProperty("properties", out var props)
                ? new JsonObject(props.EnumerateObject().Select(p => KeyValuePair.Create(p.Name, Value(p.Name, p.Value, workItem))))
                : new JsonObject(),
            "integer" => JsonValue.Create(1),
            "number" => JsonValue.Create(0.5),
            "boolean" => JsonValue.Create(true),
            _ when schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("format", out var f) && f.GetString() == "uuid"
                => JsonValue.Create(IdFor(key, workItem)),
            _ => JsonValue.Create(TextFor(key)),
        };
    }

    private static string TypeOf(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("type", out var t))
            return "string";
        return t.ValueKind == JsonValueKind.Array
            ? t.EnumerateArray().Select(x => x.GetString()).First(x => x != "null")!
            : t.GetString()!;
    }

    private Guid IdFor(string key, Guid workItem) => key switch
    {
        _ when key.Contains("class") => _class,
        "entryid" or "decisionid" => _entry,
        "attachmentid" => _attachment,
        "connectionid" or "externalconnectionid" => _connection,
        "personid" or "approverpersonids" or "chiefprogrammerid" => _person,
        "featuresetid" => _featureSet,
        "approverroleids" => BuiltInRoles.All.Single(x => x.Name == BuiltInRoles.Developer).Id,
        "findingid" or "linkid" => _comment,
        "schemachangeid" or "taskid" => Guid.NewGuid(),
        _ => workItem,
    };

    private static string TextFor(string key) => key switch
    {
        "name" or "connection" => "b-share",
        "classnames" => "Order",
        "email" => "q@b.test",
        "key" => "approvals.require-all-named",
        "value" => "false",
        "plannedfinish" => "2027-03",
        "preset" => "company",
        "decision" => "approve",
        "role" or "roles" => "stakeholder",
        "kind" => "decision",
        "severity" => "minor",
        "verdict" => "fixed",
        "status" or "statuses" => "Accepted",
        "path" => "docs/features/todo/probe.md",
        "mermaid" => "classDiagram\n  class Probe",
        "author" => "developer",
        "type" => "feature",
        "difficulty" => "small",
        "filename" => "probe.png",
        "externalid" => "1",
        "commit" or "previouscommit" => new string('a', 40),
        "deliveredat" => "2026-01-05T10:00:00Z",
        _ => "probe",
    };

    /// <summary>Everything of project B that a call from A could change, as text.</summary>
    private async Task<string> FingerprintOfB() => await _server.Db(async db =>
    {
        var text = new StringBuilder();
        void Add(string what, IEnumerable<object> rows)
        {
            foreach (var row in rows)
                text.AppendLine($"{what}: {row}");
        }

        var items = await db.WorkItems.Where(w => w.ProjectId == _projectB).ToListAsync(Ct);
        var itemIds = items.Select(w => w.Id).ToList();
        Add("item", items.OrderBy(w => w.Id).Select(w => (object)$"{w.Id} v{w.Version} {w.Status} {w.Title} author={w.AuthorId} claim={w.ClaimedById} prio={w.Priority} set={w.FeatureSetId} {w.UpdatedAt:O}"));
        Add("feature set", (await db.FeatureSets.Where(s => s.ProjectId == _projectB).ToListAsync(Ct)).OrderBy(s => s.Id)
            .Select(s => (object)$"{s.Id} {s.Name} {s.SubjectArea} cp={s.ChiefProgrammerId} {s.PlannedFinish} {s.UpdatedAt:O}"));
        Add("code sync", [await db.CodeSyncPoints.CountAsync(s => s.ProjectId == _projectB, Ct)]);
        Add("comments", [await db.WorkItemComments.CountAsync(c => itemIds.Contains(c.WorkItemId), Ct)]);
        Add("approvals", [await db.WorkItemApprovals.CountAsync(c => itemIds.Contains(c.WorkItemId), Ct)]);
        Add("documents", [await db.WorkItemDocuments.CountAsync(c => itemIds.Contains(c.WorkItemId), Ct)]);
        Add("tasks", [await db.WorkItemTasks.CountAsync(c => itemIds.Contains(c.WorkItemId), Ct)]);
        Add("item classes", [await db.WorkItemClasses.CountAsync(c => itemIds.Contains(c.WorkItemId), Ct)]);
        Add("schema changes", [await db.SchemaChanges.CountAsync(c => itemIds.Contains(c.WorkItemId), Ct)]);
        Add("attachments", (await db.Attachments.Where(a => itemIds.Contains(a.WorkItemId)).ToListAsync(Ct)).OrderBy(a => a.Id).Select(a => (object)$"{a.Id} {a.Description}"));
        Add("sync", [await db.ExternalSyncMap.CountAsync(m => itemIds.Contains(m.WorkItemId), Ct)]);

        var classes = await db.ClassProfiles.Where(c => c.ProjectId == _projectB).ToListAsync(Ct);
        var classIds = classes.Select(c => c.Id).ToList();
        Add("class", classes.OrderBy(c => c.Id).Select(c => (object)$"{c.Id} v{c.Version} {c.Name} {c.Summary}"));
        Add("decisions", [await db.ClassDecisions.CountAsync(e => classIds.Contains(e.ClassProfileId), Ct)]);
        Add("notes", [await db.ClassNotes.CountAsync(e => classIds.Contains(e.ClassProfileId), Ct)]);
        Add("changes", [await db.ClassChanges.CountAsync(e => classIds.Contains(e.ClassProfileId), Ct)]);

        var people = await db.PersonRoles.Where(pr => pr.ProjectId == _projectB).Select(pr => pr.PersonId).Distinct().ToListAsync(Ct);
        Add("person", (await db.People.Where(p => people.Contains(p.Id)).ToListAsync(Ct)).OrderBy(p => p.Id)
            .Select(p => (object)$"{p.Id} {p.Name} {p.Email}"));
        Add("member settings", (await db.MemberSettings.Where(m => m.ProjectId == _projectB).ToListAsync(Ct)).OrderBy(m => m.PersonId)
            .Select(m => (object)$"{m.PersonId} {m.NotificationAddress} core={m.NotifyOnCoreFeatures}"));
        Add("roles", (await db.PersonRoles.Where(pr => pr.ProjectId == _projectB).ToListAsync(Ct)).OrderBy(pr => pr.Id).Select(pr => (object)$"{pr.PersonId} {pr.RoleId}"));
        Add("setting", (await db.Settings.Where(s => s.ProjectId == _projectB).ToListAsync(Ct)).OrderBy(s => s.Key).Select(s => (object)$"{s.Key}={s.Value}"));
        Add("connection", (await db.ExternalConnections.Where(c => c.ProjectId == _projectB).ToListAsync(Ct)).OrderBy(c => c.Id).Select(c => (object)$"{c.Id} {c.Name} {c.BaseUrl} {c.UpdatedAt:O}"));
        return text.ToString();
    });

    private static string Difference(string before, string after)
    {
        var a = before.Split('\n').ToHashSet();
        var b = after.Split('\n').ToHashSet();
        return string.Join("\n", a.Except(b).Select(l => "- " + l).Concat(b.Except(a).Select(l => "+ " + l)));
    }

    private static async Task<JsonElement> Ok(McpClient client, string tool, object args)
    {
        var call = await HttpTestHost.Call(client, tool, args);
        Assert.False(call.IsError, $"{tool}: {call.Text}");
        return call.Text.TrimStart().StartsWith('{') || call.Text.TrimStart().StartsWith('[') ? call.Json : default;
    }

    private static string Excerpt(string text)
    {
        var i = text.IndexOf(Marker, StringComparison.OrdinalIgnoreCase);
        var start = Math.Max(0, i - 80);
        return text.Substring(start, Math.Min(180, text.Length - start));
    }
}
