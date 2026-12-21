using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fdd.Cli.Commands;

/// <summary>
/// FDD in a folder of its own, next to the codebase (`fdd init --code`): the skills, documents and MCP config are here,
/// and nothing of FDD is written into the codebase. The path is recorded with the installed templates. The agent learns
/// it from a marked block in its instructions file (CLAUDE.md), and Claude Code gets access to the folder.
/// </summary>
internal static class CodeFolder
{
    private const string BlockStart = "<!-- fdd:code start. fdd writes this block; put your own text outside it. -->";
    private const string BlockEnd = "<!-- fdd:code end -->";

    public static readonly string ClaudeSettings = Path.Combine(".claude", "settings.local.json");

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Why these two folders do not work together, or null.</summary>
    public static string? Problem(string directory, string code)
    {
        if (!Directory.Exists(code))
            return $"The code folder {code} does not exist.";
        if (Contains(code, directory))
            return $"{directory} is the code folder, or is in it. Give FDD a folder of its own next to it, for example --dir {code}-fdd.";
        if (Contains(directory, code))
            return $"The code folder {code} is in {directory}. Give FDD a folder of its own next to it.";
        if (new McpJsonFile(code).HasFddServer())
            return $"{code} uses FDD itself already ({McpJsonFile.FileName} registers an fdd server).";
        return null;
    }

    /// <summary>Records the code folder and tells the agents about it. Returns the files it wrote.</summary>
    public static async Task<IReadOnlyList<string>> Connect(string directory, string code, IReadOnlyList<AgentProfile> agents, CancellationToken ct)
    {
        await TemplateInstaller.WriteCodeFolder(directory, code, ct);
        return await Refresh(directory, agents, ct);
    }

    /// <summary>Writes the files again for this version and these agents. Does nothing for a project without a code folder.</summary>
    public static async Task<IReadOnlyList<string>> Refresh(string directory, IReadOnlyList<AgentProfile> agents, CancellationToken ct)
    {
        if (await TemplateInstaller.ReadCodeFolder(directory, ct) is not { } code)
            return [];
        var written = new List<string>();
        foreach (var name in agents.Select(InstructionsFile).Distinct())
        {
            var path = Path.Combine(directory, name);
            var text = File.Exists(path) ? await File.ReadAllTextAsync(path, ct) : "";
            await File.WriteAllTextAsync(path, WithBlock(text, Block(code)), ct);
            written.Add(name);
        }
        if (agents.Any(a => a.Name == "claude"))
        {
            GiveClaudeAccess(directory, code);
            written.Add(ClaudeSettings);
        }
        return written;
    }

    /// <summary>
    /// Makes the FDD folder a git repository of its own when it is in none: /analyze gets earlier feature files back from
    /// its history. Returns whether it did.
    /// </summary>
    public static async Task<bool> EnsureRepository(string directory)
    {
        try
        {
            return (await Git.Run(directory, "rev-parse", "--show-toplevel")).ExitCode != 0
                && (await Git.Run(directory, "init")).ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // git is not installed
        }
    }

    /// <summary>The file with standing instructions that an agent reads at the start of each session.</summary>
    private static string InstructionsFile(AgentProfile agent) => agent.Name switch
    {
        "claude" => "CLAUDE.md",
        "gemini" => "GEMINI.md",
        _ => "AGENTS.md",
    };

    private static string Block(string code) =>
        $"""
        {BlockStart}
        ## FDD works from a separate folder

        This folder holds the FDD Toolkit's files. The code is in another folder: `{code}`

        - **Code folder**: all source code, tests, build and migration files. Read, change, build and test the code there,
          with absolute paths. Run git for the code as `git -C "{code}" ...`: branches, commits, logs and diffs of the code.
        - **This folder**: `docs/` (the setup documents, the domain model, the decision records), the feature files in
          `docs/features/`, and the skills. When a skill names a path in `docs/`, it is here. Commit these files here.
        - **Never write a file of FDD into the code folder**: no skills, MCP config, feature files or FDD documents. The
          people who work there may not know about FDD. Change documents there only when the feature asks for it.
        - The code folder can have its own instructions and rules (`CLAUDE.md`, `AGENTS.md`, `README.md`, a contribution
          guide). Read them before you change code there, and follow them.
        - A commit in the code folder carries the feature's ref (FDD-...), as the skills say, so /review and /sync-code find
          it. When the user does not want refs there, leave them out, and write the commit ids into the summary of
          `submit_for_review` or `finish_fix`; a review then uses these ids.
        - The code also changes without FDD. `/sync-code` brings the records up to date with it.
        - Give each subagent that you start these two folders.
        {BlockEnd}
        """;

    internal static string WithBlock(string text, string block)
    {
        text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        block = block.Replace("\r\n", "\n", StringComparison.Ordinal);
        var start = text.IndexOf(BlockStart, StringComparison.Ordinal);
        var end = start < 0 ? -1 : text.IndexOf(BlockEnd, start, StringComparison.Ordinal);
        if (end >= 0)
            return text[..start] + block + text[(end + BlockEnd.Length)..];
        return text.Trim().Length == 0 ? block + "\n" : text.TrimEnd() + "\n\n" + block + "\n";
    }

    /// <summary>
    /// Claude Code may work in the code folder without asking for each file: permissions.additionalDirectories in the
    /// local settings, because the path is of this computer.
    /// </summary>
    private static void GiveClaudeAccess(string directory, string code)
    {
        var path = Path.Combine(directory, ClaudeSettings);
        var root = File.Exists(path)
            ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new InvalidDataException($"{path} is not a JSON object.")
            : new JsonObject();
        if (root["permissions"] is not JsonObject permissions)
            root["permissions"] = permissions = new JsonObject();
        if (permissions["additionalDirectories"] is not JsonArray folders)
            permissions["additionalDirectories"] = folders = new JsonArray();
        if (folders.All(f => f?.GetValue<string>() != code))
            folders.Add((JsonNode?)JsonValue.Create(code));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, root.ToJsonString(Indented) + "\n");
    }

    private static bool Contains(string parent, string child)
    {
        var relative = Path.GetRelativePath(parent, child);
        return relative == "." || (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !Path.IsPathRooted(relative));
    }
}
