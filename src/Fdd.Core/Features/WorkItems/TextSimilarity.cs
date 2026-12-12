using System.Text.RegularExpressions;

namespace Fdd.Core.Features.WorkItems;

/// <summary>
/// A plain word-overlap score: cheap, and good enough to pick which few earlier items the agent should read
/// (rejected ideas, earlier bugs). The agent makes the actual judgement.
/// </summary>
internal static partial class TextSimilarity
{
    private static readonly HashSet<string> StopWords =
    [
        "the", "and", "for", "with", "that", "this", "from", "into", "are", "was", "were", "will", "can", "should",
        "have", "has", "not", "but", "all", "any", "our", "their", "your", "they", "them", "when", "then", "than",
        "able", "want", "need", "new", "add", "use", "using", "make", "allow", "feature", "bug", "error", "does",
        "doesn", "don", "isn", "wrong", "when", "after", "page",
    ];

    public static HashSet<string> Words(string? text) =>
        WordPattern().Matches((text ?? "").ToLowerInvariant())
            .Select(m => Stem(m.Value))
            .Where(w => w.Length >= 3 && !StopWords.Contains(w))
            .ToHashSet();

    /// <summary>Shared words over all words, from 0 to 1, rounded.</summary>
    public static double Score(HashSet<string> a, HashSet<string> b)
    {
        var shared = a.Intersect(b).Count();
        return shared == 0 ? 0 : Math.Round((double)shared / a.Union(b).Count(), 3);
    }

    public static string Preview(string? text, int length = 300) =>
        text is null ? "" : text.Length <= length ? text : text[..length] + "…";

    /// <summary>Folds simple plurals and -ing forms so "receipts" meets "receipt".</summary>
    private static string Stem(string word) =>
        word.Length > 5 && word.EndsWith("ing", StringComparison.Ordinal) ? word[..^3]
        : word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1]
        : word;

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();
}
