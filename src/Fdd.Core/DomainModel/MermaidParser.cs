using System.Text.RegularExpressions;
using Fdd.Core.Domain.Classes;

namespace Fdd.Core.DomainModel;

public sealed record ParsedClass(string Name, IReadOnlyList<string> Members);

/// <summary>A relationship; the multiplicities are as written next to each end, e.g. "1" and "*", or null.</summary>
public sealed record ParsedRelationship(
    string From, string To, RelationshipKind Kind, string? Label, string? FromMultiplicity = null, string? ToMultiplicity = null);

public sealed record ParsedModel(
    IReadOnlyList<ParsedClass> Classes,
    IReadOnlyList<ParsedRelationship> Relationships,
    IReadOnlyList<string> Warnings);

/// <summary>
/// Reads the Mermaid class diagram in docs/domain-model.md: classes with their members, and the relationships
/// between them. Lines it does not understand become warnings rather than errors, so one odd line never blocks
/// an import. Relationships point from the dependent class to the class it depends on (child to parent,
/// whole to part, source to target of an arrow).
/// </summary>
public static partial class MermaidParser
{
    public static ParsedModel Parse(string text)
    {
        var classes = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var order = new List<string>();
        var relationships = new List<ParsedRelationship>();
        var warnings = new List<string>();

        void Ensure(string name)
        {
            if (classes.ContainsKey(name))
                return;
            classes[name] = [];
            order.Add(name);
        }

        var lines = ExtractDiagram(text, warnings);
        string? openClass = null;
        var openNamespaces = 0; // namespace blocks group classes by subject area; the classes inside are read as usual

        for (var i = 0; i < lines.Count; i++)
        {
            var line = StripComment(lines[i]).Trim();
            if (line.Length == 0)
                continue;
            var lineNo = i + 1;

            if (openClass is not null)
            {
                if (line == "}")
                {
                    openClass = null;
                    continue;
                }
                if (!line.StartsWith("<<", StringComparison.Ordinal))
                {
                    WarnIfSized(line, lineNo, warnings);
                    classes[openClass].Add(line);
                }
                continue;
            }

            if (NamespaceLine().IsMatch(line))
            {
                openNamespaces++;
                continue;
            }
            if (line == "}" && openNamespaces > 0)
            {
                openNamespaces--;
                continue;
            }

            if (line.StartsWith("direction ", StringComparison.Ordinal) || line.StartsWith("note", StringComparison.Ordinal)
                || line.StartsWith("style ", StringComparison.Ordinal) || line.StartsWith("classDef ", StringComparison.Ordinal)
                || line.StartsWith("click ", StringComparison.Ordinal) || line.StartsWith("link ", StringComparison.Ordinal)
                || line.StartsWith("callback ", StringComparison.Ordinal) || line.StartsWith("cssClass ", StringComparison.Ordinal)
                || line.StartsWith("<<", StringComparison.Ordinal))
                continue;

            if (ClassLine().Match(line) is { Success: true } c)
            {
                var name = CleanName(c.Groups["name"].Value);
                Ensure(name);
                if (c.Groups["open"].Success)
                    openClass = name;
                continue;
            }

            if (RelationLine().Match(line) is { Success: true } r)
            {
                var left = CleanName(r.Groups["left"].Value);
                var right = CleanName(r.Groups["right"].Value);
                var label = r.Groups["label"].Success ? r.Groups["label"].Value.Trim() : null;
                var lm = r.Groups["lm"].Value.Trim() is { Length: > 0 } l ? l : null;
                var rm = r.Groups["rm"].Value.Trim() is { Length: > 0 } m2 ? m2 : null;
                if (ToRelationship(left, r.Groups["arrow"].Value, right, label, lm, rm) is { } relationship)
                {
                    Ensure(left);
                    Ensure(right);
                    relationships.Add(relationship);
                }
                else
                {
                    warnings.Add($"Line {lineNo}: unknown relationship arrow \"{r.Groups["arrow"].Value}\".");
                }
                continue;
            }

            if (MemberLine().Match(line) is { Success: true } m)
            {
                var name = CleanName(m.Groups["name"].Value);
                Ensure(name);
                WarnIfSized(m.Groups["member"].Value, lineNo, warnings);
                classes[name].Add(m.Groups["member"].Value.Trim());
                continue;
            }

            warnings.Add($"Line {lineNo}: not understood: {line}");
        }

        if (openClass is not null)
            warnings.Add($"The block of class {openClass} is not closed with '}}'.");
        if (openNamespaces > 0)
            warnings.Add("A namespace block is not closed with '}'.");

        return new ParsedModel(
            order.Select(n => new ParsedClass(n, classes[n])).ToList(),
            relationships,
            warnings);
    }

    /// <summary>Renders classes and relationships back to a Mermaid class diagram, e.g. for a model slice.</summary>
    public static string Render(IEnumerable<ParsedClass> classes, IEnumerable<ParsedRelationship> relationships)
    {
        var lines = new List<string> { "classDiagram" };
        foreach (var cls in classes)
        {
            if (cls.Members.Count == 0)
            {
                lines.Add($"  class {cls.Name}");
                continue;
            }
            lines.Add($"  class {cls.Name} {{");
            lines.AddRange(cls.Members.Select(m => $"    {m}"));
            lines.Add("  }");
        }
        foreach (var r in relationships)
        {
            var label = string.IsNullOrWhiteSpace(r.Label) ? "" : $" : {r.Label}";
            var from = r.FromMultiplicity is null ? "" : $" \"{r.FromMultiplicity}\"";
            var to = r.ToMultiplicity is null ? "" : $"\"{r.ToMultiplicity}\" ";
            var fromAfter = r.FromMultiplicity is null ? "" : $"\"{r.FromMultiplicity}\" ";
            var toBefore = r.ToMultiplicity is null ? "" : $" \"{r.ToMultiplicity}\"";
            lines.Add(r.Kind switch
            {
                RelationshipKind.Inheritance => $"  {r.To}{toBefore} <|-- {fromAfter}{r.From}{label}",
                RelationshipKind.Realization => $"  {r.To}{toBefore} <|.. {fromAfter}{r.From}{label}",
                RelationshipKind.Composition => $"  {r.From}{from} *-- {to}{r.To}{label}",
                RelationshipKind.Aggregation => $"  {r.From}{from} o-- {to}{r.To}{label}",
                RelationshipKind.Dependency => $"  {r.From}{from} ..> {to}{r.To}{label}",
                _ => $"  {r.From}{from} --> {to}{r.To}{label}",
            });
        }
        return string.Join('\n', lines);
    }

    /// <summary>The lines after "classDiagram", inside a ```mermaid fence when the text is a Markdown file.</summary>
    private static List<string> ExtractDiagram(string text, List<string> warnings)
    {
        var all = (text ?? "").Replace("\r\n", "\n").Split('\n');
        var start = Array.FindIndex(all, l => StripComment(l).Trim().StartsWith("classDiagram", StringComparison.Ordinal));
        if (start < 0)
        {
            warnings.Add("No 'classDiagram' found. Only Mermaid class diagrams are read.");
            return [];
        }

        var body = new List<string>();
        for (var i = start + 1; i < all.Length; i++)
        {
            if (all[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
                break;
            body.Add(all[i]);
        }
        return body;
    }

    // The multiplicities belong to the ends they were written next to, whichever way the arrow points.
    private static ParsedRelationship? ToRelationship(string left, string arrow, string right, string? label, string? lm, string? rm) => arrow switch
    {
        // "A <|-- B": B inherits from A.
        "<|--" => new(right, left, RelationshipKind.Inheritance, label, rm, lm),
        "--|>" => new(left, right, RelationshipKind.Inheritance, label, lm, rm),
        "<|.." => new(right, left, RelationshipKind.Realization, label, rm, lm),
        "..|>" => new(left, right, RelationshipKind.Realization, label, lm, rm),
        // "A *-- B": A is made of B.
        "*--" => new(left, right, RelationshipKind.Composition, label, lm, rm),
        "--*" => new(right, left, RelationshipKind.Composition, label, rm, lm),
        "o--" => new(left, right, RelationshipKind.Aggregation, label, lm, rm),
        "--o" => new(right, left, RelationshipKind.Aggregation, label, rm, lm),
        "..>" => new(left, right, RelationshipKind.Dependency, label, lm, rm),
        "<.." => new(right, left, RelationshipKind.Dependency, label, rm, lm),
        "-->" or "--" => new(left, right, RelationshipKind.Association, label, lm, rm),
        "<--" => new(right, left, RelationshipKind.Association, label, rm, lm),
        ".." => new(left, right, RelationshipKind.Dependency, label, lm, rm),
        _ => null,
    };

    private static void WarnIfSized(string member, int lineNo, List<string> warnings)
    {
        if (SizedType().IsMatch(member))
            warnings.Add($"Line {lineNo}: \"{member.Trim()}\" has a size in parentheses, which Mermaid draws as a method. " +
                         "Leave the size out, e.g. +decimal Price, not +decimal(10,2) Price. It was kept as written.");
    }

    /// <summary>Drops generic markers ("List~int~") and backticks around names.</summary>
    private static string CleanName(string raw) => GenericPart().Replace(raw.Trim().Trim('`'), "");

    private static string StripComment(string line)
    {
        var index = line.IndexOf("%%", StringComparison.Ordinal);
        return index >= 0 ? line[..index] : line;
    }

    // class Name, class Name {, class Name~T~ {, class Name["Label"] {
    [GeneratedRegex(@"^namespace\s+[`\w.~-]+\s*\{\s*$")]
    private static partial Regex NamespaceLine();

    [GeneratedRegex(@"^class\s+(?<name>[`\w~]+)(?:\[""[^""]*""\])?\s*(?<open>\{)?\s*$")]
    private static partial Regex ClassLine();

    // Left "1" arrow "*" Right : label
    [GeneratedRegex(@"^(?<left>[`\w~]+)\s*(?:""(?<lm>[^""]*)""\s*)?(?<arrow><\|--|--\|>|<\|\.\.|\.\.\|>|\*--|--\*|o--|--o|\.\.>|<\.\.|-->|<--|--|\.\.)\s*(?:""(?<rm>[^""]*)""\s*)?(?<right>[`\w~]+)\s*(?::\s*(?<label>.+))?$")]
    private static partial Regex RelationLine();

    // A database size in a member, e.g. decimal(10,2), nvarchar(200) or varchar(max): Mermaid draws it as a method.
    [GeneratedRegex(@"\(\s*(?:\d+(?:\s*,\s*\d+)?|max)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex SizedType();

    // Name : +member
    [GeneratedRegex(@"^(?<name>[`\w~]+)\s*:\s*(?<member>.+)$")]
    private static partial Regex MemberLine();

    [GeneratedRegex(@"~[^~]*~")]
    private static partial Regex GenericPart();
}
