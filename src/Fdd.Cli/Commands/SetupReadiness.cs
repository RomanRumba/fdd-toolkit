using System.Text.RegularExpressions;

namespace Fdd.Cli.Commands;

/// <summary>
/// What the setup must define before agents work alone (`fdd agent ready`, and the start of `fdd agent loop`): each
/// stage is a fresh agent that knows only the repository, and the panel checks every gate against these documents. A
/// section that is still the template (only its heading and comments) gives an agent nothing to follow.
/// </summary>
internal static partial class SetupReadiness
{
    /// <summary>The documents in docs/, with the sections that must have text.</summary>
    public static readonly IReadOnlyList<(string File, string[] Sections)> Required =
    [
        ("project-description.md", ["What the system is", "Who uses it", "Main parts"]),
        ("coding-rules.md", ["Summary", "Architecture", "Request pipeline and cross-cutting concerns", "Data access",
            "Configuration and secrets", "Tests", "Enforced by tools"]),
        ("db-overview.md", ["Database", "How it works", "What counts as core"]),
        ("hosting-stack.md", ["Where it runs", "Environments", "Limits"]),
        ("restrictions.md", ["What is not allowed", "Security and private data"]),
    ];

    public const string DomainModel = "domain-model.md";

    /// <summary>What is missing, one line each, or nothing when agents can start.</summary>
    public static async Task<IReadOnlyList<string>> Gaps(string projectDirectory, CancellationToken ct)
    {
        var gaps = new List<string>();
        var docs = Path.Combine(projectDirectory, "docs");
        foreach (var (file, sections) in Required)
        {
            var path = Path.Combine(docs, file);
            if (!File.Exists(path))
            {
                gaps.Add($"docs/{file} is missing.");
                continue;
            }
            var found = Sections(await File.ReadAllTextAsync(path, ct));
            foreach (var section in sections)
            {
                if (!found.TryGetValue(section, out var text))
                    gaps.Add($"docs/{file} has no section \"## {section}\".");
                else if (!HasText(text))
                    gaps.Add($"docs/{file}: \"{section}\" is still the template.");
            }
        }

        var model = Path.Combine(docs, DomainModel);
        if (!File.Exists(model) || !HasClasses(await File.ReadAllTextAsync(model, ct)))
            gaps.Add($"docs/{DomainModel} has no classes: /model for a new project, /import-domain-model for a database that exists.");

        if (!Directory.Exists(Path.Combine(docs, "decisions")) || !Directory.EnumerateFiles(Path.Combine(docs, "decisions"), "*.md")
                .Any(f => !Path.GetFileName(f).Equals("README.md", StringComparison.OrdinalIgnoreCase)))
            gaps.Add("docs/decisions/ has no decision record: /setup-project writes one for each big choice of the architecture.");

        // Changed, staged or new files: agents work in a worktree of a commit, so they never see them.
        string[] setup = ["--", "docs", "CLAUDE.md", "AGENTS.md"];
        var changed = new SortedSet<string>(StringComparer.Ordinal);
        string[][] lists = [["diff", "--name-only", "HEAD", .. setup], ["ls-files", "--others", "--exclude-standard", .. setup]];
        foreach (var args in lists)
        {
            var (code, output) = await Git.Run(projectDirectory, args);
            if (code == 0)
                changed.UnionWith(output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        if (changed.Count > 0)
            gaps.Add("These setup files are not committed, and agents see only what is in git: " + string.Join(", ", changed) + ".");
        return gaps;
    }

    /// <summary>`fdd agent ready`: prints the gaps. 0 when there are none.</summary>
    public static async Task<int> Report(CliEnvironment env, string projectDirectory, CancellationToken ct)
    {
        var gaps = await Gaps(projectDirectory, ct);
        if (gaps.Count == 0)
        {
            await env.Out.WriteLineAsync("The setup is ready for agents: every setup document is filled in and committed. Next: /vision.");
            return 0;
        }
        await env.Out.WriteLineAsync(Explain(gaps));
        return 1;
    }

    public static string Explain(IReadOnlyList<string> gaps) =>
        "The setup is not ready for agents that work alone. Each agent knows only what these documents say, and the agent "
        + "panel checks every change against them. Fill them in with /setup-project, commit them, and run fdd agent ready again:\n"
        + string.Join('\n', gaps.Select(g => "  - " + g));

    /// <summary>The text under each "## " heading, without the comments.</summary>
    internal static Dictionary<string, string> Sections(string markdown)
    {
        var text = Comment().Replace(markdown, "");
        var sections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? current = null;
        var body = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (current is not null)
                    sections[current] = string.Join('\n', body);
                current = line[3..].Trim();
                body.Clear();
            }
            else if (current is not null && !line.StartsWith("# ", StringComparison.Ordinal))
            {
                body.Add(line);
            }
        }
        if (current is not null)
            sections[current] = string.Join('\n', body);
        return sections;
    }

    /// <summary>True when a line has more than list marks: "- " alone is a template line.</summary>
    internal static bool HasText(string section) =>
        section.Split('\n').Any(l => l.Trim().TrimStart('-', '*').Trim().Length > 0);

    internal static bool HasClasses(string markdown)
    {
        var start = markdown.IndexOf("```mermaid", StringComparison.Ordinal);
        if (start < 0)
            return false;
        var end = markdown.IndexOf("```", start + 10, StringComparison.Ordinal);
        var diagram = markdown[(start + 10)..(end < 0 ? markdown.Length : end)];
        return diagram.Split('\n').Select(l => l.Trim())
            .Any(l => l.Length > 0 && l != "classDiagram" && !l.StartsWith("%%", StringComparison.Ordinal));
    }

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();
}
