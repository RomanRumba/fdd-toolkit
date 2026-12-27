using Fdd.Core.Domain.WorkItems;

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
    public const string AnalyzeAutomatically = "analysis.automatic";
    public const string CriticizeAfterAnalyze = "analysis.criticize-after-analyze";
    public const string ExternalSyncWinner = "sync.winner";
    public const string ClassKnowledgeWindowDays = "classes.knowledge-window-days";
    public const string CoreHighCutoff = "core.high-cutoff";
    public const string CoreLowCutoff = "core.low-cutoff";
    public const string ClaimHours = "queue.claim-hours";

    // Branches and checks. The commands run on the machine of the one who starts agents.
    public const string FeatureBranches = "git.feature-branches";
    public const string MainBranch = "git.main-branch";
    public const string TestCommand = "checks.test";
    public const string StyleCommand = "checks.style";

    // What AI agents (people of kind agent) may do on their own. Only a human changes these settings,
    // so an agent never gives itself more rights.
    public const string AgentsEnabled = "agents.enabled";
    public const string AgentsAddFeature = "agents.add-feature";
    public const string AgentsApproveFeature = "agents.approve-feature";
    public const string AgentsClarifyFeature = "agents.clarify-feature";
    public const string AgentsAnalyze = "agents.analyze";
    public const string AgentsConfirmAnalysis = "agents.confirm-analysis";
    public const string AgentsPlan = "agents.plan";
    public const string AgentsDesign = "agents.design";
    public const string AgentsDesignReview = "agents.design-review";
    public const string AgentsBuild = "agents.build";
    public const string AgentsCodeReview = "agents.code-review";
    public const string AgentsCompleteFeature = "agents.complete-feature";
    public const string AgentsBugs = "agents.bugs";
    public const string AgentsSchema = "agents.schema";
    public const string AgentsMaxReviewRounds = "agents.max-review-rounds";
    public const string AgentsPauseWhenWaiting = "agents.pause-when-waiting";
    public const string AgentsFeatureExperts = "agents.experts.feature";
    public const string AgentsAnalysisExperts = "agents.experts.analysis";
    public const string AgentsDesignExperts = "agents.experts.design";
    public const string AgentsCodeExperts = "agents.experts.code";

    /// <summary>The setting that names the experts of the agent panel at each review gate.</summary>
    public static readonly IReadOnlyDictionary<ReviewGate, string> ExpertsOfGate = new Dictionary<ReviewGate, string>
    {
        [ReviewGate.Feature] = AgentsFeatureExperts,
        [ReviewGate.Analysis] = AgentsAnalysisExperts,
        [ReviewGate.Design] = AgentsDesignExperts,
        [ReviewGate.Code] = AgentsCodeExperts,
    };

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
            // An approved feature is analyzed, and its analysis criticized, without anyone asking for it.
            [AnalyzeAutomatically] = new(SettingKind.Boolean, "true"),
            [CriticizeAfterAnalyze] = new(SettingKind.Boolean, "true"),
            [ExternalSyncWinner] = new(SettingKind.Choice, "toolkit", Choices: ["toolkit", "external"]),
            [ClassKnowledgeWindowDays] = new(SettingKind.Integer, "14", Min: 1, Max: 365),
            [CoreHighCutoff] = new(SettingKind.Fraction, "0.7"),
            [CoreLowCutoff] = new(SettingKind.Fraction, "0.2"),
            // How long a developer's claim on an AI job lasts before someone else may take it.
            [ClaimHours] = new(SettingKind.Integer, "4", Min: 1, Max: 72),
            // Each feature on its own branch, which goes back to the main branch when the feature is finished and the checks pass.
            [FeatureBranches] = new(SettingKind.Boolean, "true"),
            // Empty: the branch that is checked out at the first start, or the repository's default branch.
            [MainBranch] = new(SettingKind.Text, ""),
            // The commands that must pass before code is merged: build and tests, and the tool checks of the coding rules.
            [TestCommand] = new(SettingKind.Text, ""),
            [StyleCommand] = new(SettingKind.Text, ""),
            // The kill switch: false refuses every change an agent asks for.
            [AgentsEnabled] = new(SettingKind.Boolean, "true"),
            // Steps that decide what is built or accepted start with a human; the technical work starts with agents.
            [AgentsAddFeature] = new(SettingKind.Boolean, "false"),
            [AgentsApproveFeature] = new(SettingKind.Boolean, "false"),
            [AgentsClarifyFeature] = new(SettingKind.Boolean, "false"),
            [AgentsAnalyze] = new(SettingKind.Boolean, "true"),
            [AgentsConfirmAnalysis] = new(SettingKind.Boolean, "false"),
            [AgentsPlan] = new(SettingKind.Boolean, "true"),
            [AgentsDesign] = new(SettingKind.Boolean, "true"),
            [AgentsDesignReview] = new(SettingKind.Boolean, "true"),
            [AgentsBuild] = new(SettingKind.Boolean, "true"),
            [AgentsCodeReview] = new(SettingKind.Boolean, "true"),
            [AgentsCompleteFeature] = new(SettingKind.Boolean, "false"),
            [AgentsBugs] = new(SettingKind.Boolean, "true"),
            [AgentsSchema] = new(SettingKind.Boolean, "false"),
            // After this many code reviews that asked for changes, agents stop building the feature: a human takes it.
            [AgentsMaxReviewRounds] = new(SettingKind.Integer, "3", Min: 1, Max: 20),
            // A hand-off stops taking work while this many built features wait for a human's approval. 0: never.
            [AgentsPauseWhenWaiting] = new(SettingKind.Integer, "0", Min: 0, Max: 100),
            // The experts of the agent panel at each gate, each a fresh agent session. One expert checks all areas before
            // there is code; the code, the last check before completion, gets one expert for each area.
            [AgentsFeatureExperts] = new(SettingKind.Experts, PanelExperts.General),
            [AgentsAnalysisExperts] = new(SettingKind.Experts, PanelExperts.General),
            [AgentsDesignExperts] = new(SettingKind.Experts, PanelExperts.General),
            [AgentsCodeExperts] = new(SettingKind.Experts, PanelExperts.Join(PanelExperts.Specialists)),
        };

    /// <summary>What each agent setting allows, for refusals and for the agent itself.</summary>
    public static readonly IReadOnlyDictionary<string, string> AgentSteps = new Dictionary<string, string>
    {
        [AgentsAddFeature] = "add new features",
        [AgentsApproveFeature] = "approve or reject features",
        [AgentsClarifyFeature] = "answer questions about a feature and change it",
        [AgentsAnalyze] = "analyze and criticize features",
        [AgentsConfirmAnalysis] = "confirm an analysis and decide whether it touches the core system",
        [AgentsPlan] = "set priorities and plan feature sets",
        [AgentsDesign] = "design features",
        [AgentsDesignReview] = "review designs",
        [AgentsBuild] = "build features",
        [AgentsCodeReview] = "review code",
        [AgentsCompleteFeature] = "confirm that a feature is complete",
        [AgentsBugs] = "report, assess, fix and verify bugs",
        [AgentsSchema] = "mark schema changes applied, including the DBA sign-off",
    };
}

public enum SettingKind
{
    Boolean,
    Integer,
    /// <summary>A number from 0 to 1.</summary>
    Fraction,
    Choice,
    /// <summary>One line of free text; can be empty.</summary>
    Text,
    /// <summary>Names of panel experts, separated by commas, in the order they are asked.</summary>
    Experts,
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

            case SettingKind.Text:
                return value.Length > 500 || value.Any(char.IsControl)
                    ? (null, "Expected one line of at most 500 characters.")
                    : (value, null);

            case SettingKind.Experts:
                var names = PanelExperts.Parse(value);
                if (names.Count is 0 or > PanelExperts.MaxPerGate)
                    return (null, $"Expected 1 to {PanelExperts.MaxPerGate} names of experts, separated by commas, for example security,hosting,coding.");
                if (names.FirstOrDefault(n => !PanelExperts.IsName(n)) is { } wrong)
                    return (null, $"\"{wrong}\" is not the name of an expert.");
                return names.Distinct().Count() == names.Count
                    ? (PanelExperts.Join(names), null)
                    : (null, "Name each expert one time.");

            default:
                throw new ArgumentOutOfRangeException(nameof(Kind));
        }
    }
}
