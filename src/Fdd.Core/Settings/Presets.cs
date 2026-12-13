using static Fdd.Core.Settings.SettingKeys;

namespace Fdd.Core.Settings;

/// <summary>
/// The presets offered during setup instead of answering every rule question. Each fills in the
/// Settings table, and every value can be changed later. Values come from the design doc's preset table.
/// </summary>
public static class Presets
{
    public const string Solo = "solo";
    public const string SmallTeam = "small-team";
    public const string Company = "company";

    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> All =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            // One person holds every role: nobody else could approve, so no step asks them to approve their own work.
            // The code is still reviewed: a fresh agent, which did not see the build, reviews it for them.
            [Solo] = new Dictionary<string, string>
            {
                [MinimumApprovals] = "0",
                [DesignReviewBeforeBuild] = "false",
                [ConfirmAnalysisResults] = "false",
                [DbaSignOffOnLargeSchemaChanges] = "false",
                [CodeReviewBeforeCompletion] = "true",
            },
            [SmallTeam] = new Dictionary<string, string>
            {
                [MinimumApprovals] = "1",
                [DesignReviewBeforeBuild] = "true",
                [ConfirmAnalysisResults] = "true",
                [DbaSignOffOnLargeSchemaChanges] = "true",
                [CodeReviewBeforeCompletion] = "true",
            },
            [Company] = new Dictionary<string, string>
            {
                [MinimumApprovals] = "2",
                [DesignReviewBeforeBuild] = "true",
                [ConfirmAnalysisResults] = "true",
                [DbaSignOffOnLargeSchemaChanges] = "true",
                [CodeReviewBeforeCompletion] = "true",
            },
        };
}
