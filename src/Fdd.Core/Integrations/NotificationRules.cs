using System.Text.Json;
using System.Text.RegularExpressions;

namespace Fdd.Core.Integrations;

/// <summary>
/// The events that can send a message, and who receives each. The recipients are fixed by the toolkit; the project
/// chooses which events send anything and words the messages.
/// </summary>
public static class NotificationEvents
{
    /// <summary>To the named approvers and the holders of the named roles.</summary>
    public const string FeatureSubmitted = "feature-submitted";
    /// <summary>To the author.</summary>
    public const string DecisionRecorded = "decision-recorded";
    /// <summary>To the author and the developers: it waits for analysis.</summary>
    public const string FeatureAccepted = "feature-accepted";
    /// <summary>To the author.</summary>
    public const string FeatureRejected = "feature-rejected";
    /// <summary>To the author.</summary>
    public const string ClarificationRequested = "clarification-requested";
    /// <summary>To the author.</summary>
    public const string FeatureAnalyzed = "feature-analyzed";
    /// <summary>To the people marked to hear about core features.</summary>
    public const string CoreFeatureFlagged = "core-feature-flagged";
    /// <summary>To the senior developers.</summary>
    public const string DesignReviewRequested = "design-review-requested";
    /// <summary>To the designer.</summary>
    public const string DesignReviewed = "design-reviewed";
    /// <summary>To the developers.</summary>
    public const string CodeReviewRequested = "code-review-requested";
    /// <summary>To the builder.</summary>
    public const string CodeReviewed = "code-reviewed";
    /// <summary>To the author.</summary>
    public const string FeatureCompleted = "feature-completed";
    /// <summary>To the developers.</summary>
    public const string BugReported = "bug-reported";
    /// <summary>To the reporter.</summary>
    public const string BugReadyToTest = "bug-ready-to-test";
    /// <summary>To the reporter: a developer asked them a question about the bug.</summary>
    public const string BugQuestionAsked = "bug-question-asked";
    /// <summary>To the developer who asked: the question was answered.</summary>
    public const string BugQuestionAnswered = "bug-question-answered";
    /// <summary>To the human developers: an agent's build passed its code review and waits for them to confirm completion.</summary>
    public const string AgentWorkReady = "agent-work-ready";
    /// <summary>To the human developers: agents failed the build's code review too often, so a human takes it over.</summary>
    public const string AgentEscalated = "agent-escalated";
    /// <summary>
    /// To the human senior developers and project owners: the agent panel sent work at a review gate to a human, because
    /// it changes the hosting infrastructure, adds a security risk or changes the coding structure, or because agents
    /// failed the panel too often.
    /// </summary>
    public const string HumanReviewNeeded = "human-review-needed";

    public static readonly IReadOnlyList<string> All =
    [
        FeatureSubmitted, DecisionRecorded, FeatureAccepted, FeatureRejected, ClarificationRequested, FeatureAnalyzed,
        CoreFeatureFlagged, DesignReviewRequested, DesignReviewed, CodeReviewRequested, CodeReviewed, FeatureCompleted,
        BugReported, BugReadyToTest, BugQuestionAsked, BugQuestionAnswered, AgentWorkReady, AgentEscalated, HumanReviewNeeded,
    ];

    /// <summary>Placeholders a template may use.</summary>
    public static readonly IReadOnlyList<string> Placeholders =
        ["title", "id", "author", "by", "decision", "reason", "status", "likelihood", "reasons", "severity", "question", "answer", "gate"];
}

/// <summary>Message templates per event, e.g. "New feature waiting for your approval: {title}". An event left out sends nothing.</summary>
public sealed partial record NotificationRules(IReadOnlyDictionary<string, string> Messages)
{
    public static (NotificationRules? Rules, string? Problem) Parse(string json)
    {
        NotificationRules? rules;
        try
        {
            rules = JsonSerializer.Deserialize<NotificationRules>(json, SyncMapping.Json);
        }
        catch (JsonException e)
        {
            return (null, $"The rules are not valid: {e.Message}");
        }
        if (rules?.Messages is not { Count: > 0 } messages)
            return (null, "The rules name no events. Give at least one message, or turn notifications off.");

        if (messages.Keys.FirstOrDefault(k => !NotificationEvents.All.Contains(k)) is { } unknown)
            return (null, $"Unknown event \"{unknown}\". Events: {string.Join(", ", NotificationEvents.All)}.");
        if (messages.FirstOrDefault(m => string.IsNullOrWhiteSpace(m.Value)) is { Key: { } empty })
            return (null, $"The message for {empty} is empty.");
        var badPlaceholder = messages.Values
            .SelectMany(t => Placeholder().Matches(t).Select(m => m.Groups[1].Value))
            .FirstOrDefault(p => !NotificationEvents.Placeholders.Contains(p));
        if (badPlaceholder is not null)
            return (null, $"Unknown placeholder {{{badPlaceholder}}}. Placeholders: {string.Join(", ", NotificationEvents.Placeholders.Select(p => $"{{{p}}}"))}.");

        return (rules, null);
    }

    public string ToJson() => JsonSerializer.Serialize(this, SyncMapping.Json);

    /// <summary>Fills a template; placeholders with no value become empty.</summary>
    public static string Render(string template, IReadOnlyDictionary<string, string?> values) =>
        Placeholder().Replace(template, m => values.TryGetValue(m.Groups[1].Value, out var value) ? value ?? "" : "").Trim();

    [GeneratedRegex(@"\{([a-z]+)\}")]
    private static partial Regex Placeholder();
}
