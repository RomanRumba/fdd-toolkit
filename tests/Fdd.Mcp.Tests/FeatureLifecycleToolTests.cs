using Fdd.Core.Domain.People;

namespace Fdd.Mcp.Tests;

/// <summary>The feature lifecycle driven the way an agent drives it: only through MCP tool calls.</summary>
public sealed class FeatureLifecycleToolTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private McpTestHost _mcp = null!;
    private Guid _owner, _author, _approver, _senior, _developer;

    public async ValueTask InitializeAsync()
    {
        _mcp = await McpTestHost.Start();
        _owner = await _mcp.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner);
        _author = await _mcp.AddPerson("Sam Author", BuiltInRoles.Stakeholder);
        _approver = await _mcp.AddPerson("Alex Approver", BuiltInRoles.Stakeholder);
        _senior = await _mcp.AddPerson("Chris Senior", BuiltInRoles.SeniorDeveloper);
        _developer = await _mcp.AddPerson("Dana Developer", BuiltInRoles.Developer);

        _mcp.ActAs(_owner);
        var preset = await _mcp.Call("apply_preset", new { preset = "small-team" });
        Assert.False(preset.IsError, preset.ToString());
    }

    public async ValueTask DisposeAsync() => await _mcp.DisposeAsync();

    [Fact]
    public void The_server_tells_the_agent_to_write_short_STE_replies_that_end_with_the_next_step()
    {
        var instructions = _mcp.Client.ServerInstructions;
        Assert.NotNull(instructions);
        Assert.Contains("ASD-STE100", instructions);
        Assert.Contains("Next step: end every reply in FDD work with the next step", instructions);
    }

    [Fact]
    public async Task The_server_lists_its_tools_with_read_only_hints()
    {
        var tools = await _mcp.Client.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(
            ["add_attachment", "add_class_entry", "add_comment", "add_person", "add_task", "agent_activity", "answer_reporter_question", "apply_preset", "approve_result", "approve_vision", "ask_reporter", "assess_bug", "assign_role", "cancel_work_item", "change_setting", "claim_job",
             "close_as_rejected", "complete_feature", "confirm_analysis", "create_class", "create_feature", "create_feature_set", "dismiss_finding", "find_similar_bugs", "find_similar_rejected", "finish_fix",
             "get_analysis", "get_bug", "get_build", "get_class_knowledge", "get_code_sync", "get_design", "get_document", "get_external_item", "get_hand_off", "get_model_slice", "get_progress", "get_settings", "get_vision", "get_work_item", "give_to_agents", "hand_over_draft",
             "import_domain_model", "leave_for_human", "list_attachments", "list_comments", "list_connections", "list_panel_experts", "list_people", "list_schema_changes", "list_todo", "mark_schema_change_applied", "merge_classes", "next_job",
             "pin_class_entry", "place_features", "plan_feature_set", "record_bug_verdict", "record_code_sync", "record_decision", "record_delivered_feature", "record_feature_file", "record_findings", "record_handoff", "record_panel_verdict", "record_review_verdict", "record_vision_check", "release_job", "remove_attachment", "remove_connection", "remove_feature_set", "remove_panel_expert", "remove_role", "report_bug", "request_clarification",
             "resolve_clarification", "resolve_missing_external", "retire_class", "return_to_build", "review_design", "save_analysis", "save_bug_report", "save_design", "save_draft", "save_vision", "search_classes", "search_work_items", "send_test_notification", "session_start", "set_core_flag", "set_notification_rules", "set_panel_expert",
             "set_priorities", "set_sync_mapping", "start_vision_round",
             "submit_feature", "submit_for_review", "supersede_decision", "sync_now", "update_class_summary", "update_feature", "update_feature_set", "update_person", "update_task"],
            tools.Select(t => t.Name).Order());
        Assert.True(tools.Single(t => t.Name == "get_work_item").ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.NotEqual(true, tools.Single(t => t.Name == "record_decision").ProtocolTool.Annotations?.ReadOnlyHint);
    }

    [Fact]
    public void The_server_reports_the_package_version()
    {
        Assert.Matches(@"^\d+\.\d+\.\d+", Fdd.Mcp.Hosting.McpServerSetup.ServerVersion);
        Assert.Equal(Fdd.Mcp.Hosting.McpServerSetup.ServerVersion, _mcp.Client.ServerInfo?.Version);
    }

    [Fact]
    public async Task A_feature_goes_from_idea_to_accepted_through_tools_alone()
    {
        _mcp.ActAs(_author);
        var created = await _mcp.Call("create_feature", new { title = "Calculate the total of a sale", description = "At checkout." });
        Assert.False(created.IsError, created.ToString());
        Assert.Equal("Draft", created.Json.GetProperty("status").GetString());
        var id = created.Json.GetProperty("id").GetGuid();

        var people = await _mcp.Call("list_people");
        var me = people.Json.GetProperty("people").EnumerateArray().Single(p => p.GetProperty("isYou").GetBoolean());
        Assert.Equal(_author, me.GetProperty("id").GetGuid());

        var submitted = await _mcp.Call("submit_feature", new { workItemId = id, approverPersonIds = new[] { _approver } });
        Assert.False(submitted.IsError, submitted.ToString());
        Assert.Equal("WaitingForApproval", submitted.Json.GetProperty("status").GetString());
        Assert.Equal(1, submitted.Json.GetProperty("approvalsPending").GetInt32());

        _mcp.ActAs(_approver);
        var approved = await _mcp.Call("record_decision", new { workItemId = id, decision = "approve" });
        Assert.False(approved.IsError, approved.ToString());
        Assert.Equal("Accepted", approved.Json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Approval_by_role_works_through_role_ids_from_list_people()
    {
        _mcp.ActAs(_author);
        var id = (await _mcp.Call("create_feature", new { title = "Export sales to CSV", description = "" })).Json.GetProperty("id").GetGuid();
        var roles = (await _mcp.Call("list_people")).Json.GetProperty("roles").EnumerateArray();
        var seniorRole = roles.Single(r => r.GetProperty("name").GetString() == BuiltInRoles.SeniorDeveloper).GetProperty("id").GetGuid();

        var submitted = await _mcp.Call("submit_feature", new { workItemId = id, approverRoleIds = new[] { seniorRole } });
        Assert.False(submitted.IsError, submitted.ToString());

        _mcp.ActAs(_senior);
        var approved = await _mcp.Call("record_decision", new { workItemId = id, decision = "approve" });
        Assert.Equal("Accepted", approved.Json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_developer_picks_up_an_accepted_feature_and_sends_it_back_for_clarification()
    {
        _mcp.ActAs(_author);
        var id = (await _mcp.Call("create_feature", new { title = "Calculate the total of a sale", description = "" })).Json.GetProperty("id").GetGuid();
        await _mcp.Call("save_draft", new { workItemId = id, content = "# Calculate the total of a sale\n\nUse case" });
        await _mcp.Call("submit_feature", new { workItemId = id, approverPersonIds = new[] { _approver } });
        _mcp.ActAs(_approver);
        await _mcp.Call("record_decision", new { workItemId = id, decision = "approve" });

        _mcp.ActAs(_developer);
        var start = await _mcp.Call("session_start");
        Assert.Contains(start.Json.GetProperty("waitingForAnalysis").EnumerateArray(), w => w.GetProperty("id").GetGuid() == id);

        var claim = await _mcp.Call("claim_job", new { workItemId = id });
        Assert.False(claim.IsError, claim.ToString());
        var path = claim.Json.GetProperty("featureFilePath").GetString();
        Assert.Contains("Use case", claim.Json.GetProperty("documentContent").GetString());

        var recorded = await _mcp.Call("record_feature_file", new { workItemId = id, path });
        Assert.Equal(path, recorded.Json.GetProperty("featureFilePath").GetString());

        var sentBack = await _mcp.Call("request_clarification", new { workItemId = id, comment = "Are taxes included?" });
        Assert.False(sentBack.IsError, sentBack.ToString());
        Assert.Equal(path, sentBack.Json.GetProperty("fileToRemove").GetString());
        Assert.Equal("NeedsClarification", sentBack.Json.GetProperty("workItem").GetProperty("status").GetString());

        _mcp.ActAs(_author);
        var resolved = await _mcp.Call("resolve_clarification", new { workItemId = id, content = "Use case, taxes included.", materialChange = false });
        Assert.Equal("Accepted", resolved.Json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_domain_model_is_imported_sliced_and_owned_through_tools()
    {
        _mcp.ActAs(_senior);
        var imported = await _mcp.Call("import_domain_model", new
        {
            mermaid = "# Domain model\n\n```mermaid\nclassDiagram\n  Customer --> Order : places\n  Order *-- OrderLine\n```\n",
        });
        Assert.False(imported.IsError, imported.ToString());
        Assert.Equal(3, imported.Json.GetProperty("added").GetArrayLength());

        var slice = await _mcp.Call("get_model_slice", new { classNames = new[] { "Customer" }, hops = 1 });
        Assert.Contains("Customer --> Order : places", slice.Json.GetProperty("mermaid").GetString());

        var order = (await _mcp.Call("search_classes", new { text = "order" })).Json.EnumerateArray().First().GetProperty("id").GetGuid();
        var entry = await _mcp.Call("add_class_entry", new { classId = order, kind = "decision", text = "Totals are stored.", reason = "Reports.", author = "owner-agent" });
        Assert.False(entry.IsError, entry.ToString());

        var knowledge = await _mcp.Call("get_class_knowledge", new { classId = order });
        Assert.Equal("Totals are stored.", knowledge.Json.GetProperty("recent")[0].GetProperty("text").GetString());
        Assert.Equal("OwnerAgent", knowledge.Json.GetProperty("recent")[0].GetProperty("author").GetString());

        var badKind = await _mcp.Call("add_class_entry", new { classId = order, kind = "rumour", text = "x" });
        Assert.StartsWith("Invalid:", badKind.Text);

        // The import gives each class's id and version, so an agent writes summaries and pinned rules at once.
        var customer = imported.Json.GetProperty("classes").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "Customer");
        var summary = await _mcp.Call("update_class_summary", new
        {
            classId = customer.GetProperty("id").GetGuid(), summary = "A person who orders.", classVersion = customer.GetProperty("version").GetInt64(),
        });
        Assert.False(summary.IsError, summary.ToString());
        var rule = await _mcp.Call("add_class_entry", new { classId = order, kind = "note", text = "An order has at least one line.", reason = "Owner.", pinned = true });
        Assert.False(rule.IsError, rule.ToString());
        Assert.Contains("An order has at least one line.", (await _mcp.Call("get_class_knowledge", new { classId = order })).Json.GetProperty("pinned").ToString());
    }

    [Fact]
    public async Task Arguments_of_the_wrong_type_get_a_message_that_says_how_to_correct_them()
    {
        _mcp.ActAs(_senior);

        var wrong = await _mcp.Call("search_classes", new { text = "order", limit = "ten" });

        Assert.True(wrong.IsError);
        Assert.Contains("The arguments for search_classes could not be read (at limit: expected integer, got string)", wrong.Text);
        Assert.Contains("call again", wrong.Text);
        Assert.True(wrong.Text.Length < 600, wrong.Text);

        // A list of objects sent as a list of strings: the message names the place, so the agent knows what to fix.
        var strings = await _mcp.Call("save_analysis", new
        {
            workItemId = Guid.NewGuid(), requirements = new[] { "List the food." }, ownerClassId = Guid.NewGuid(),
            touchedClassIds = new[] { "Item" }, difficulty = "low", coreLikelihood = 0.1, coreReasons = "None.", colour = "red",
        });
        Assert.True(strings.IsError);
        Assert.Contains(
            "(at requirements[0]: expected object, got string; touchedClassIds[0]: expected an id (a GUID), got \"Item\"; " +
            "colour: the tool has no such argument)", strings.Text);
    }

    [Fact]
    public async Task A_feature_is_analyzed_and_confirmed_through_tools()
    {
        _mcp.ActAs(_author);
        var id = (await _mcp.Call("create_feature", new { title = "Apply a discount to an order", description = "" })).Json.GetProperty("id").GetGuid();
        await _mcp.Call("save_draft", new { workItemId = id, content = "# Apply a discount to an order" });
        await _mcp.Call("submit_feature", new { workItemId = id, approverPersonIds = new[] { _approver } });
        _mcp.ActAs(_approver);
        await _mcp.Call("record_decision", new { workItemId = id, decision = "approve" });

        _mcp.ActAs(_senior);
        await _mcp.Call("import_domain_model", new { mermaid = "classDiagram\n  Customer --> Order" });
        var order = (await _mcp.Call("search_classes", new { text = "order" })).Json[0].GetProperty("id").GetGuid();
        await _mcp.Call("claim_job", new { workItemId = id });

        var badDifficulty = await _mcp.Call("save_analysis", new
        {
            workItemId = id, ownerClassId = order, touchedClassIds = new[] { order }, difficulty = "trivial",
            coreLikelihood = 0.1, coreReasons = "x",
            requirements = new[] { new { kind = "functional", text = "Apply a discount." } },
        });
        Assert.StartsWith("Invalid:", badDifficulty.Text);

        var saved = await _mcp.Call("save_analysis", new
        {
            workItemId = id,
            requirements = new[] { new { kind = "functional", text = "Apply a discount." }, new { kind = "non-functional", text = "Fast." } },
            ownerClassId = order,
            touchedClassIds = new[] { order },
            schemaChanges = new[] { new { classId = order, description = "Add column Order.DiscountRate", impact = "small" } },
            difficulty = "medium",
            coreLikelihood = 0.5,
            coreReasons = "Order is used by invoicing.",
        });
        Assert.False(saved.IsError, saved.ToString());
        Assert.Equal(("NeedsConfirmation", true), (saved.Json.GetProperty("core").GetString(), saved.Json.GetProperty("awaitingConfirmation").GetBoolean()));

        var confirmed = await _mcp.Call("confirm_analysis", new { workItemId = id, touchesCoreSystem = false });
        Assert.False(confirmed.IsError, confirmed.ToString());
        Assert.Equal("Analyzed", confirmed.Json.GetProperty("status").GetString());
        Assert.Equal("Confirmed", confirmed.Json.GetProperty("schemaChanges")[0].GetProperty("status").GetString());

        var findings = await _mcp.Call("record_findings", new
        {
            workItemId = id,
            source = "criticize",
            findings = new[] { new { severity = "major", text = "Discounts on refunds are not covered.", evidence = "Use case step 3" } },
        });
        Assert.False(findings.IsError, findings.ToString());
        var findingId = findings.Json.GetProperty("findingIds")[0].GetGuid();
        Assert.Single((await _mcp.Call("session_start")).Json.GetProperty("findingsToReview").EnumerateArray());

        var dismissed = await _mcp.Call("dismiss_finding", new { workItemId = id, findingId, reason = "Refunds are a separate feature." });
        Assert.False(dismissed.IsError, dismissed.ToString());
        Assert.Empty((await _mcp.Call("session_start")).Json.GetProperty("findingsToReview").EnumerateArray());

        var todo = await _mcp.Call("list_todo");
        Assert.Equal(id, todo.Json.GetProperty("ready")[0].GetProperty("id").GetGuid());

        _mcp.ActAs(_author);
        var planned = await _mcp.Call("set_priorities", new { priorities = new[] { new { workItemId = id, priority = 1 } } });
        Assert.False(planned.IsError, planned.ToString());
        Assert.Equal(1, planned.Json.GetProperty("ready")[0].GetProperty("priority").GetInt32());
        _mcp.ActAs(_senior);

        var badSeverity = await _mcp.Call("record_findings", new
        {
            workItemId = id, source = "criticize",
            findings = new[] { new { severity = "huge", text = "x", evidence = "y" } },
        });
        Assert.StartsWith("Invalid:", badSeverity.Text);
    }

    [Fact]
    public async Task A_draft_is_saved_and_read_back_through_tools()
    {
        _mcp.ActAs(_author);
        var id = (await _mcp.Call("create_feature", new { title = "Calculate the total of a sale", description = "" })).Json.GetProperty("id").GetGuid();

        var saved = await _mcp.Call("save_draft", new { workItemId = id, content = "# Calculate the total of a sale\n\n## Open questions\n- Taxes?" });
        Assert.False(saved.IsError, saved.ToString());
        Assert.Equal(1, saved.Json.GetProperty("version").GetInt32());

        var read = await _mcp.Call("get_document", new { workItemId = id });
        Assert.Contains("Taxes?", read.Json.GetProperty("content").GetString());
    }

    [Fact]
    public async Task Optional_parameters_are_optional_in_the_tool_schema()
    {
        var tools = await _mcp.Client.ListToolsAsync(cancellationToken: Ct);

        string[] Required(string tool) => tools.Single(t => t.Name == tool).ProtocolTool.InputSchema
            .GetProperty("required").EnumerateArray().Select(e => e.GetString()!).Order().ToArray();

        Assert.Equal(["workItemId"], Required("submit_feature"));
        Assert.Equal(["decision", "workItemId"], Required("record_decision"));
    }

    [Fact]
    public async Task A_refused_call_comes_back_as_a_tool_error_with_the_rule()
    {
        _mcp.ActAs(_developer);

        var result = await _mcp.Call("create_feature", new { title = "Calculate the total of a sale", description = "" });

        Assert.True(result.IsError);
        Assert.StartsWith("Denied:", result.Text);
        Assert.Contains(BuiltInRoles.Stakeholder, result.Text);
    }

    [Fact]
    public async Task A_rejection_without_a_reason_and_an_unknown_decision_are_refused()
    {
        _mcp.ActAs(_author);
        var id = (await _mcp.Call("create_feature", new { title = "Print receipts", description = "" })).Json.GetProperty("id").GetGuid();
        await _mcp.Call("submit_feature", new { workItemId = id, approverPersonIds = new[] { _approver } });
        _mcp.ActAs(_approver);

        var noReason = await _mcp.Call("record_decision", new { workItemId = id, decision = "reject" });
        var unknown = await _mcp.Call("record_decision", new { workItemId = id, decision = "maybe" });

        Assert.StartsWith("Invalid:", noReason.Text);
        Assert.StartsWith("Invalid:", unknown.Text);
    }

    [Fact]
    public async Task A_rejected_feature_is_closed_by_its_author()
    {
        _mcp.ActAs(_author);
        var id = (await _mcp.Call("create_feature", new { title = "Gift wrapping", description = "" })).Json.GetProperty("id").GetGuid();
        await _mcp.Call("submit_feature", new { workItemId = id, approverPersonIds = new[] { _approver } });
        _mcp.ActAs(_approver);
        await _mcp.Call("record_decision", new { workItemId = id, decision = "reject", reason = "Not this year." });

        _mcp.ActAs(_author);
        var closed = await _mcp.Call("close_as_rejected", new { workItemId = id, reason = "Agreed." });

        Assert.False(closed.IsError, closed.ToString());
        Assert.Equal("Rejected", closed.Json.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Settings_are_read_and_changed_through_tools_by_a_project_owner_only()
    {
        _mcp.ActAs(_owner);
        var changed = await _mcp.Call("change_setting", new { key = "approvals.minimum", value = "2" });
        Assert.False(changed.IsError, changed.ToString());
        var minimum = changed.Json.EnumerateArray().Single(s => s.GetProperty("key").GetString() == "approvals.minimum");
        Assert.Equal("2", minimum.GetProperty("value").GetString());
        Assert.False(minimum.GetProperty("isDefault").GetBoolean());

        _mcp.ActAs(_developer);
        var refused = await _mcp.Call("change_setting", new { key = "approvals.minimum", value = "1" });
        Assert.StartsWith("Denied:", refused.Text);
    }

    [Fact]
    public async Task A_work_item_that_does_not_exist_is_not_found()
    {
        _mcp.ActAs(_author);

        var result = await _mcp.Call("get_work_item", new { workItemId = Guid.CreateVersion7() });

        Assert.StartsWith("NotFound:", result.Text);
    }
}
