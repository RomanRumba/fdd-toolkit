using Fdd.Core.Abstractions;
using Fdd.Core.Domain.People;
using Fdd.Core.Features.Settings.Commands.ApplyPreset;
using Fdd.Core.Features.Settings.Commands.ChangeSetting;
using Fdd.Core.Persistence;
using Fdd.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Tests.Features.Settings;

public sealed class SettingsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_project_with_no_saved_settings_uses_the_defaults()
    {
        await using var host = await CoreTestHost.Start();

        var settings = await host.Db(db => db.LoadSettingsAsync(host.ProjectId, Ct));

        Assert.Equal(1, settings.MinimumApprovals);
        Assert.Equal(14, settings.ClassKnowledgeWindowDays);
        Assert.Equal(0.7, settings.CoreHighCutoff);
        Assert.True(settings.AnalyzeAutomatically);
        Assert.True(settings.CriticizeAfterAnalyze);
    }

    [Fact]
    public async Task Applying_a_preset_fills_the_settings_and_audits_each_value()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner));

        var result = await host.Send(new ApplyPresetCommand(Presets.Company));

        Assert.True(result.IsSuccess, result.ToString());
        var settings = await host.Db(db => db.LoadSettingsAsync(host.ProjectId, Ct));
        Assert.Equal(2, settings.MinimumApprovals);
        Assert.True(settings.CodeReviewBeforeCompletion);
        var history = await host.Db(db => db.SettingsHistory.ToListAsync(Ct));
        Assert.Equal(Presets.All[Presets.Company].Count, history.Count);
        Assert.All(history, h => Assert.Equal(host.User.PersonId, h.ChangedById));
    }

    [Fact]
    public async Task Changing_a_setting_records_the_old_and_new_value()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Casey Ceo", BuiltInRoles.Ceo));
        await host.Send(new ApplyPresetCommand(Presets.SmallTeam));

        var result = await host.Send(new ChangeSettingCommand(SettingKeys.MinimumApprovals, " 3 "));

        Assert.True(result.IsSuccess, result.ToString());
        var change = await host.Db(db => db.SettingsHistory
            .SingleAsync(h => h.Key == SettingKeys.MinimumApprovals && h.NewValue == "3", Ct));
        Assert.Equal("1", change.OldValue);
    }

    [Fact]
    public async Task Setting_a_value_to_what_it_already_is_writes_no_audit_row()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner));
        await host.Send(new ChangeSettingCommand(SettingKeys.MinimumApprovals, "2"));

        await host.Send(new ChangeSettingCommand(SettingKeys.MinimumApprovals, "2"));

        Assert.Equal(1, await host.Db(db => db.SettingsHistory.CountAsync(Ct)));
    }

    [Theory]
    [InlineData(SettingKeys.MinimumApprovals, "zero")]
    [InlineData(SettingKeys.MinimumApprovals, "-1")]
    [InlineData(SettingKeys.DesignReviewBeforeBuild, "maybe")]
    [InlineData(SettingKeys.CoreHighCutoff, "1.5")]
    [InlineData(SettingKeys.ExternalSyncWinner, "both")]
    [InlineData("no.such.setting", "true")]
    public async Task Bad_values_and_unknown_keys_are_refused(string key, string value)
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner));

        var result = await host.Send(new ChangeSettingCommand(key, value));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
        Assert.Equal(0, await host.Db(db => db.Settings.CountAsync(Ct)));
    }

    [Fact]
    public async Task Only_admins_the_ceo_and_project_owners_change_settings()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Sam Stakeholder", BuiltInRoles.Stakeholder, BuiltInRoles.SeniorDeveloper));

        var change = await host.Send(new ChangeSettingCommand(SettingKeys.MinimumApprovals, "1"));
        var preset = await host.Send(new ApplyPresetCommand(Presets.Solo));

        Assert.Equal(ErrorKind.Denied, change.Error?.Kind);
        Assert.Equal(ErrorKind.Denied, preset.Error?.Kind);
    }

    [Fact]
    public async Task An_unknown_preset_is_refused()
    {
        await using var host = await CoreTestHost.Start();
        host.ActAs(await host.AddPerson("Pat Owner", BuiltInRoles.ProjectOwner));

        var result = await host.Send(new ApplyPresetCommand("enterprise"));

        Assert.Equal(ErrorKind.Invalid, result.Error?.Kind);
    }
}
