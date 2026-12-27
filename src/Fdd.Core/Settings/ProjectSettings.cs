using System.Globalization;
using Fdd.Core.Domain.WorkItems;
using static Fdd.Core.Settings.SettingKeys;

namespace Fdd.Core.Settings;

/// <summary>
/// A project's settings as typed values, with defaults for anything not saved.
/// Handlers load this once and pass it to the domain methods that need it.
/// </summary>
public sealed class ProjectSettings
{
    private readonly IReadOnlyDictionary<string, string> _values;

    private ProjectSettings(IReadOnlyDictionary<string, string> values) => _values = values;

    public static ProjectSettings Defaults { get; } = From(new Dictionary<string, string>());

    public static ProjectSettings From(IReadOnlyDictionary<string, string> saved)
    {
        var values = Definitions.ToDictionary(d => d.Key, d => d.Value.Default);
        foreach (var (key, value) in saved)
        {
            if (Definitions.TryGetValue(key, out var definition) && definition.Normalize(value).Value is { } normalized)
                values[key] = normalized;
        }
        return new ProjectSettings(values);
    }

    public int MinimumApprovals => Int(SettingKeys.MinimumApprovals);
    public bool DesignReviewBeforeBuild => Bool(SettingKeys.DesignReviewBeforeBuild);
    public bool ConfirmAnalysisResults => Bool(SettingKeys.ConfirmAnalysisResults);
    public bool DbaSignOffOnLargeSchemaChanges => Bool(SettingKeys.DbaSignOffOnLargeSchemaChanges);
    public bool CodeReviewBeforeCompletion => Bool(SettingKeys.CodeReviewBeforeCompletion);
    public bool AnalyzeAutomatically => Bool(SettingKeys.AnalyzeAutomatically);
    public bool CriticizeAfterAnalyze => Bool(SettingKeys.CriticizeAfterAnalyze);
    public string ExternalSyncWinner => _values[SettingKeys.ExternalSyncWinner];
    public int ClassKnowledgeWindowDays => Int(SettingKeys.ClassKnowledgeWindowDays);
    public double CoreHighCutoff => Fraction(SettingKeys.CoreHighCutoff);
    public double CoreLowCutoff => Fraction(SettingKeys.CoreLowCutoff);
    public TimeSpan ClaimDuration => TimeSpan.FromHours(Int(SettingKeys.ClaimHours));

    public string this[string key] => _values[key];

    /// <summary>Whether agents may do the step that this agent setting (agents.*) controls.</summary>
    public bool AgentsMay(string agentStepKey) => Bool(agentStepKey);

    public bool FeatureBranches => Bool(SettingKeys.FeatureBranches);
    public int AgentsPauseWhenWaiting => Int(SettingKeys.AgentsPauseWhenWaiting);

    public int AgentsMaxReviewRounds => Int(SettingKeys.AgentsMaxReviewRounds);

    /// <summary>The experts of the agent panel at a review gate, in the order they are asked.</summary>
    public IReadOnlyList<string> ExpertsAt(ReviewGate gate) => PanelExperts.Parse(_values[ExpertsOfGate[gate]]);

    private bool Bool(string key) => _values[key] == "true";

    private int Int(string key) => int.Parse(_values[key], CultureInfo.InvariantCulture);

    private double Fraction(string key) => double.Parse(_values[key], CultureInfo.InvariantCulture);
}
