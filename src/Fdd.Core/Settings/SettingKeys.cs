namespace Fdd.Core.Settings;

/// <summary>
/// The rule settings each project turns on or off. Asked about during setup (or filled in by a preset),
/// saved in the Settings table, and changeable later. A changed setting applies to all features,
/// including ones already in progress.
/// </summary>
public static class SettingKeys
{
    public const string MinimumApprovals = "approvals.minimum";
    public const string DesignReviewBeforeBuild = "gates.design-review-before-build";
    public const string ConfirmAnalysisResults = "gates.confirm-analysis-results";
    public const string DbaSignOffOnLargeSchemaChanges = "gates.dba-sign-off-on-large-schema-changes";
    public const string CodeReviewBeforeCompletion = "gates.code-review-before-completion";
    public const string CriticizeAfterAnalyze = "analysis.criticize-after-analyze";
    public const string ExternalSyncWinner = "sync.winner";
    public const string ClassKnowledgeWindowDays = "classes.knowledge-window-days";
    public const string CoreHighCutoff = "core.high-cutoff";
    public const string CoreLowCutoff = "core.low-cutoff";
    public const string ClaimHours = "queue.claim-hours";

    /// <summary>Every known key, its kind, and its value when nothing has been saved.</summary>
    public static readonly IReadOnlyDictionary<string, SettingDefinition> Definitions =
        new Dictionary<string, SettingDefinition>
        {
            // How many people must approve a feature (every named approver does). 0: no approval, as in solo.
            [MinimumApprovals] = new(SettingKind.Integer, "1", Min: 0, Max: 20),
            [DesignReviewBeforeBuild] = new(SettingKind.Boolean, "true"),
            [ConfirmAnalysisResults] = new(SettingKind.Boolean, "true"),
            [DbaSignOffOnLargeSchemaChanges] = new(SettingKind.Boolean, "true"),
            [CodeReviewBeforeCompletion] = new(SettingKind.Boolean, "true"),
            [CriticizeAfterAnalyze] = new(SettingKind.Boolean, "false"),
            [ExternalSyncWinner] = new(SettingKind.Choice, "toolkit", Choices: ["toolkit", "external"]),
            [ClassKnowledgeWindowDays] = new(SettingKind.Integer, "14", Min: 1, Max: 365),
            [CoreHighCutoff] = new(SettingKind.Fraction, "0.7"),
            [CoreLowCutoff] = new(SettingKind.Fraction, "0.2"),
            // How long a developer's claim on an AI job lasts before someone else may take it.
            [ClaimHours] = new(SettingKind.Integer, "4", Min: 1, Max: 72),
        };
}

public enum SettingKind
{
    Boolean,
    Integer,
    /// <summary>A number from 0 to 1.</summary>
    Fraction,
    Choice,
}

public sealed record SettingDefinition(
    SettingKind Kind, string Default, int? Min = null, int? Max = null, IReadOnlyList<string>? Choices = null)
{
    /// <summary>Checks a value and returns it in its stored form, or the reason it is refused.</summary>
    public (string? Value, string? Problem) Normalize(string? raw)
    {
        var value = raw?.Trim() ?? "";
        switch (Kind)
        {
            case SettingKind.Boolean:
                return bool.TryParse(value, out var b)
                    ? (b ? "true" : "false", null)
                    : (null, "Expected true or false.");

            case SettingKind.Integer:
                if (!int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var i))
                    return (null, "Expected a whole number.");
                if (i < Min || i > Max)
                    return (null, $"Expected a number from {Min} to {Max}.");
                return (i.ToString(System.Globalization.CultureInfo.InvariantCulture), null);

            case SettingKind.Fraction:
                if (!double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) || d is < 0 or > 1)
                    return (null, "Expected a number from 0 to 1, such as 0.7.");
                return (d.ToString(System.Globalization.CultureInfo.InvariantCulture), null);

            case SettingKind.Choice:
                var match = Choices?.FirstOrDefault(c => string.Equals(c, value, StringComparison.OrdinalIgnoreCase));
                return match is null
                    ? (null, $"Expected one of: {string.Join(", ", Choices ?? [])}.")
                    : (match, null);

            default:
                throw new ArgumentOutOfRangeException(nameof(Kind));
        }
    }
}
