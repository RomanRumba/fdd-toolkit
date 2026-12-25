using System.Text.RegularExpressions;

namespace Fdd.Core.Domain.WorkItems;

/// <summary>
/// The experts of an agent panel, by name. Four are built in; a project can add its own (<see cref="Projects.ProjectExpert"/>).
/// The settings <c>agents.experts.*</c> name the experts of each review gate, separated by commas.
/// </summary>
public static partial class PanelExperts
{
    /// <summary>One expert that checks the areas of security, hosting and coding in one session.</summary>
    public const string General = "general";
    /// <summary>Looks for new security risks.</summary>
    public const string Security = "security";
    /// <summary>Knows how the system is hosted, and looks for changes to that infrastructure.</summary>
    public const string Hosting = "hosting";
    /// <summary>Follows the project's coding setup, and looks for decisions that change the coding structure.</summary>
    public const string Coding = "coding";

    /// <summary>The experts that check one area each. They take the place of <see cref="General"/> after a round with problems.</summary>
    public static readonly IReadOnlyList<string> Specialists = [Security, Hosting, Coding];

    public static readonly IReadOnlyList<string> BuiltIn = [General, .. Specialists];

    /// <summary>A panel job is saved as the stage of a hand-off, so the name must fit there.</summary>
    public const int NameLength = WorkItemComment.StageLength - 6; // "panel-"

    /// <summary>The most experts at one gate. Each one is an agent session.</summary>
    public const int MaxPerGate = 6;

    /// <summary>The length of a list of names in the database.</summary>
    public const int ListLength = MaxPerGate * (NameLength + 1) + 50; // the built-in ones can take the place of "general"

    public static bool IsName(string? name) => name is not null && name.Length <= NameLength && NamePattern().IsMatch(name);

    public static IReadOnlyList<string> Parse(string? list) =>
        (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.ToLowerInvariant()).ToList();

    public static string Join(IEnumerable<string> names) => string.Join(",", names);

    [GeneratedRegex("^[a-z][a-z0-9]*(-[a-z0-9]+)*$")]
    private static partial Regex NamePattern();
}
