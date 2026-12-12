using System.Text;

namespace Fdd.Core.Features.Documents;

/// <summary>
/// What changed in a feature's write-up since the version approvers saw before: the approved version, or (when none
/// was approved yet, e.g. after a rejection) the previous version. Lines starting with "+" were added, "-" removed,
/// and " " are unchanged context; "@@ line N @@" says where each part starts in the new version.
/// </summary>
public sealed record DocumentChanges(
    int SinceVersion,
    string Since,
    int Version,
    int LinesAdded,
    int LinesRemoved,
    string Diff,
    bool Truncated);

/// <summary>A line diff (longest common subsequence) for Markdown documents of a few hundred lines.</summary>
internal static class TextDiff
{
    public const int ContextLines = 2;
    public const int MaxDiffLines = 300;

    /// <summary>Above this many changed lines on each side, the whole block is shown as removed and added.</summary>
    private const int MaxCompared = 3000;

    public static DocumentChanges Compare(int sinceVersion, string since, string oldText, int version, string newText)
    {
        var a = Split(oldText);
        var b = Split(newText);
        var ops = Diff(a, b);

        var added = ops.Count(o => o.Kind == '+');
        var removed = ops.Count(o => o.Kind == '-');
        var (diff, truncated) = Render(ops);
        return new DocumentChanges(sinceVersion, since, version, added, removed, diff, truncated);
    }

    /// <summary>"+3 / -1 lines since the approved version 2"; for short notes.</summary>
    public static string Describe(DocumentChanges c) =>
        $"changed since the {c.Since} version {c.SinceVersion}: +{c.LinesAdded} / -{c.LinesRemoved} lines";

    private static string[] Split(string text) =>
        text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');

    private readonly record struct Op(char Kind, string Line, int NewLine);

    private static List<Op> Diff(string[] a, string[] b)
    {
        var start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start])
            start++;
        var endA = a.Length;
        var endB = b.Length;
        while (endA > start && endB > start && a[endA - 1] == b[endB - 1])
        {
            endA--;
            endB--;
        }

        var ops = new List<Op>(a.Length + b.Length);
        for (var i = 0; i < start; i++)
            ops.Add(new Op(' ', a[i], i + 1));

        var n = endA - start;
        var m = endB - start;
        if (n > MaxCompared || m > MaxCompared)
        {
            for (var i = start; i < endA; i++)
                ops.Add(new Op('-', a[i], start + 1));
            for (var j = start; j < endB; j++)
                ops.Add(new Op('+', b[j], j + 1));
        }
        else
        {
            // lcs[i, j]: the longest common subsequence of a[start+i..endA) and b[start+j..endB).
            var lcs = new int[n + 1, m + 1];
            for (var i = n - 1; i >= 0; i--)
                for (var j = m - 1; j >= 0; j--)
                    lcs[i, j] = a[start + i] == b[start + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);

            int x = 0, y = 0;
            while (x < n || y < m)
            {
                if (x < n && y < m && a[start + x] == b[start + y])
                {
                    ops.Add(new Op(' ', a[start + x], start + y + 1));
                    x++;
                    y++;
                }
                else if (x < n && (y == m || lcs[x + 1, y] >= lcs[x, y + 1]))
                {
                    ops.Add(new Op('-', a[start + x], start + y + 1)); // removed lines come before the lines that replace them
                    x++;
                }
                else
                {
                    ops.Add(new Op('+', b[start + y], start + y + 1));
                    y++;
                }
            }
        }

        for (var j = endB; j < b.Length; j++)
            ops.Add(new Op(' ', b[j], j + 1));
        return ops;
    }

    /// <summary>Only the changed lines with a little context, in parts that each start with "@@ line N @@".</summary>
    private static (string Diff, bool Truncated) Render(List<Op> ops)
    {
        var keep = new bool[ops.Count];
        for (var i = 0; i < ops.Count; i++)
        {
            if (ops[i].Kind == ' ')
                continue;
            for (var k = Math.Max(0, i - ContextLines); k <= Math.Min(ops.Count - 1, i + ContextLines); k++)
                keep[k] = true;
        }

        var text = new StringBuilder();
        var lines = 0;
        var previous = -2;
        for (var i = 0; i < ops.Count; i++)
        {
            if (!keep[i])
                continue;
            if (lines >= MaxDiffLines)
                return (text.ToString(), true);
            if (i != previous + 1)
            {
                text.Append("@@ line ").Append(ops[i].NewLine).Append(" @@\n");
                lines++;
            }
            text.Append(ops[i].Kind).Append(ops[i].Line).Append('\n');
            lines++;
            previous = i;
        }
        return (text.ToString(), false);
    }
}
