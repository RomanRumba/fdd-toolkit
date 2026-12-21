using Fdd.Core.Features.WorkItems.Commands.UpdateFeature;
using Fdd.Core.Tests.Features.Panel;
using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Features.Approvals.Commands.RecordDecision;
using Fdd.Core.Features.People.Commands.AddPerson;
using Fdd.Core.Features.People.Queries.ListPeople;
using Fdd.Core.Features.Review.Commands.ConfirmCompletion;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Features.WorkItems.Commands.AddComment;
using Fdd.Core.Features.WorkItems.Commands.ClaimJob;
using Fdd.Core.Features.WorkItems.Commands.CreateFeature;
using Fdd.Core.Features.WorkItems.Commands.SaveDraft;
using Fdd.Core.Features.WorkItems.Commands.SubmitFeature;
using Fdd.Core.Settings;

namespace Fdd.Core.Tests.Features.People;

/// <summary>AI agents: people of kind agent, limited by the project's agents.* settings, which only humans change.</summary>
public sealed class AgentTests : IAsyncLifetime
{
    private CoreTestHost _host = null!;
    private Guid _owner, _dev, _agent;

    public async ValueTask InitializeAsync()
    {
        _host = await CoreTestHost.Start();
        _owner = await _host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner, BuiltInRoles.Stakeholder);
        _dev = await _host.AddPerson("Dana Developer", BuiltInRoles.Developer);
        // The agent holds every role, so only the agent rules can refuse it.
        _agent = await _host.AddAgent("Builder Agent", [.. BuiltInRoles.All.Select(r => r.Name)]);
        _host.ActAs(_owner);
        await _host.Send(new ApplyPresetCommand(Presets.Solo)); // a submitted feature is accepted at once
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task By_default_an_agent_adds_no_feature_and_confirms_no_completion()
    {
        _host.ActAs(_agent);

        var created = await _host.Send(new CreateFeatureCommand("Export orders", ""));
        Assert.Equal(ErrorKind.Denied, created.Error?.Kind);
        Assert.Contains(SettingKeys.AgentsAddFeature, created.Error!.Message);

        var completed = await _host.Send(new ConfirmCompletionCommand(Guid.NewGuid(), "# Final"));
        Assert.Equal(ErrorKind.Denied, completed.Error?.Kind); // refused before the feature is even looked up
        Assert.Contains(SettingKeys.AgentsCompleteFeature, completed.Error!.Message);
    }

    [Fact]
    public async Task An_agent_adds_a_feature_when_the_project_allows_it_and_only_a_panel_of_agents_approves_one()
    {
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsAddFeature, "true"));
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsApproveFeature, "true"));
        _host.ActAs(_agent);

        var id = (await _host.Send(new CreateFeatureCommand("Export orders", ""))).Value;
        Assert.True((await _host.Send(new SaveDraftCommand(id, "# Export orders"))).IsSuccess);
        Assert.True((await _host.Send(new SubmitFeatureCommand(id, []))).IsSuccess);
        Assert.Equal("analyze", (await _host.Send(new ClaimJobCommand(id))).Value.Job); // solo: accepted at once

        // With an approver named, no agent decides alone, not even another one: a panel of three agents does.
        var second = (await _host.Send(new CreateFeatureCommand("Print a receipt", ""))).Value;
        await _host.Send(new SaveDraftCommand(second, "# Print a receipt"));
        var owners = BuiltInRoles.All.Single(r => r.Name == BuiltInRoles.ProjectOwner).Id;
        Assert.True((await _host.Send(new SubmitFeatureCommand(second, [ApproverRef.Role(owners)]))).IsSuccess);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new RecordDecisionCommand(second, ApprovalDecision.Approved, null))).Error?.Kind);

        var other = await _host.AddAgent("Approver Agent", BuiltInRoles.ProjectOwner);
        _host.ActAs(other);
        Assert.Contains("panel", (await _host.Send(new RecordDecisionCommand(second, ApprovalDecision.Approved, null))).Error!.Message);
        Assert.Equal(PanelStep.Passed, (await _host.RunPanel(_agent, second)).Step);
        Assert.Equal("analyze", (await _host.Send(new ClaimJobCommand(second))).Value.Job);
    }

    [Fact]
    public async Task An_agent_cannot_give_itself_more_rights()
    {
        _host.ActAs(_agent);

        Assert.Equal(ErrorKind.Denied, (await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsApproveFeature, "true"))).Error?.Kind);
        Assert.Equal(ErrorKind.Denied, (await _host.Send(new AddPersonCommand("Helper", "helper@agents.local", [BuiltInRoles.Developer], null, Agent: true))).Error?.Kind);
    }

    [Fact]
    public async Task A_step_that_is_off_for_agents_is_refused_with_its_setting_and_turning_it_on_allows_it()
    {
        _host.ActAs(_agent);
        var refused = await _host.Send(new UpdateFeatureCommand(Guid.NewGuid(), "# Changed"));
        Assert.Equal(ErrorKind.Denied, refused.Error?.Kind); // agents.clarify-feature is off by default
        Assert.Contains(SettingKeys.AgentsClarifyFeature, refused.Error!.Message);

        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsClarifyFeature, "true"));
        _host.ActAs(_agent);
        Assert.Equal(ErrorKind.NotFound, (await _host.Send(new UpdateFeatureCommand(Guid.NewGuid(), "# Changed"))).Error?.Kind);
    }

    [Fact]
    public async Task An_agent_claims_only_the_jobs_agents_may_do_and_the_job_stays_for_a_human()
    {
        var first = await Accepted("Export the orders of a month");
        _host.ActAs(_agent);
        Assert.Equal("analyze", (await _host.Send(new ClaimJobCommand(first))).Value.Job); // agents.analyze is on

        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsAnalyze, "false"));
        var second = await Accepted("Print a receipt");
        _host.ActAs(_agent);
        var refused = await _host.Send(new ClaimJobCommand(second));
        Assert.Equal(ErrorKind.Denied, refused.Error?.Kind);
        Assert.Contains(SettingKeys.AgentsAnalyze, refused.Error!.Message);

        _host.ActAs(_dev); // humans are not limited by the agent settings
        Assert.Equal("analyze", (await _host.Send(new ClaimJobCommand(second))).Value.Job);
    }

    [Fact]
    public async Task The_kill_switch_stops_every_change_an_agent_asks_for()
    {
        var id = await Accepted("Export the orders of a month");
        _host.ActAs(_agent);
        Assert.True((await _host.Send(new AddCommentCommand(id, "Starting."))).IsSuccess);

        _host.ActAs(_owner);
        await _host.Send(new ChangeSettingCommand(SettingKeys.AgentsEnabled, "false"));
        _host.ActAs(_agent);
        var refused = await _host.Send(new AddCommentCommand(id, "Still here."));
        Assert.Equal(ErrorKind.Denied, refused.Error?.Kind);
        Assert.Contains(SettingKeys.AgentsEnabled, refused.Error!.Message);

        _host.ActAs(_dev);
        Assert.True((await _host.Send(new AddCommentCommand(id, "A human goes on."))).IsSuccess);
    }

    [Fact]
    public async Task An_owner_adds_an_agent_and_the_list_of_people_shows_it()
    {
        var added = await _host.Send(new AddPersonCommand("Reviewer Agent", "reviewer@agents.local", [BuiltInRoles.Developer], null, Agent: true));

        Assert.True(added.IsSuccess, added.ToString());
        var people = (await _host.Query(new ListPeopleQuery())).People;
        Assert.True(people.Single(p => p.Id == added.Value).IsAgent);
        Assert.False(people.Single(p => p.Id == _dev).IsAgent);

        // An email belongs to a human or to an agent, never both.
        var clash = await _host.Send(new AddPersonCommand("Dana", "dana.developer@example.test", [BuiltInRoles.Developer], null, Agent: true));
        Assert.Equal(ErrorKind.Conflict, clash.Error?.Kind);
    }

    /// <summary>A feature written and submitted by the owner (a human), accepted at once in solo.</summary>
    private async Task<Guid> Accepted(string title)
    {
        _host.ActAs(_owner);
        var id = (await _host.Send(new CreateFeatureCommand(title, ""))).Value;
        await _host.Send(new SaveDraftCommand(id, $"# {title}"));
        Assert.True((await _host.Send(new SubmitFeatureCommand(id, []))).IsSuccess);
        return id;
    }
}
