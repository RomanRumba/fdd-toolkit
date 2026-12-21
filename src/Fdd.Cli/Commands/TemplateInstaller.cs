using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fdd.Cli.Commands;

internal sealed record InstallReport(IReadOnlyList<string> Installed, IReadOnlyList<string> Kept);

/// <summary>What an update did, file by file (paths relative to the project).</summary>
/// <param name="Updated">Unchanged since they were installed, so replaced with the new version.</param>
/// <param name="KeptChanged">Changed by someone since they were installed: kept, with the new version written next to them as .new.</param>
/// <param name="KeptUnknown">Installed before the toolkit recorded what it installed, and not the same as the new version: kept, with .new.</param>
/// <param name="KeptFilledIn">Setup documents someone filled in: kept, with no .new (the template is only a starting point).</param>
internal sealed record UpdateReport(
    IReadOnlyList<string> Added,
    IReadOnlyList<string> Updated,
    int UpToDate,
    IReadOnlyList<string> KeptChanged,
    IReadOnlyList<string> KeptUnknown,
    IReadOnlyList<string> KeptFilledIn);

/// <summary>
/// Copies the embedded templates into a project: skills to the agent's skills folder, setup documents to docs/.
/// Never overwrites a file someone changed, because the user owns and edits these files. What it installs is recorded
/// in <see cref="RecordFile"/> (a fingerprint per file), so that an update can tell a file nobody touched, which it
/// may replace, from a file someone changed, which it keeps.
/// </summary>
internal static class TemplateInstaller
{
    private const string Prefix = "fdd-templates/";

    /// <summary>The record of installed files, in the project root. Commit it with the skill files.</summary>
    public const string RecordFile = ".fdd-templates.json";

    /// <summary>The extension of a new version written next to a file someone changed.</summary>
    public const string NewVersionExtension = ".new";

    /// <summary>Template paths, relative to /templates, with forward slashes.</summary>
    public static IReadOnlyList<string> Templates { get; } = typeof(TemplateInstaller).Assembly
        .GetManifestResourceNames()
        .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
        .Select(n => n[Prefix.Length..].Replace('\\', '/'))
        .Order(StringComparer.Ordinal)
        .ToList();

    /// <summary>Where a template goes: a skill to each agent's skills folder (once per folder), a setup document to docs/.</summary>
    public static IReadOnlyList<string> TargetPaths(string template, IReadOnlyList<AgentProfile> agents) =>
        template.StartsWith("skills/", StringComparison.Ordinal)
            ? agents.Select(a => a.SkillsDirectory).Distinct().Select(d => TargetPath(template, d)).ToList()
            : [TargetPath(template, "")];

    public static string TargetPath(string template, string skillsDirectory) => template switch
    {
        _ when template.StartsWith("skills/", StringComparison.Ordinal) =>
            Path.Combine(skillsDirectory, template["skills/".Length..].Replace('/', Path.DirectorySeparatorChar)),
        _ when template.StartsWith("docs/", StringComparison.Ordinal) =>
            Path.Combine("docs", template["docs/".Length..].Replace('/', Path.DirectorySeparatorChar)),
        _ => throw new InvalidOperationException($"No install location for template {template}."),
    };

    /// <summary>Installs the templates that are missing; keeps every file that exists. Records what it installed.</summary>
    public static async Task<InstallReport> Install(string projectDirectory, IReadOnlyList<AgentProfile> agents, CancellationToken ct)
    {
        var installed = new List<string>();
        var kept = new List<string>();
        var record = await ReadRecord(projectDirectory, ct);

        foreach (var template in Templates)
        foreach (var relative in TargetPaths(template, agents))
        {
            var target = Path.Combine(projectDirectory, relative);
            var content = ReadTemplate(template);
            if (File.Exists(target))
            {
                kept.Add(relative);
                // A file that is exactly the template can be recorded, so a later update may replace it.
                if (Fingerprint(await File.ReadAllBytesAsync(target, ct)) == Fingerprint(content))
                    record[Key(relative)] = Fingerprint(content);
                continue;
            }

            await Write(target, content, ct);
            record[Key(relative)] = Fingerprint(content);
            installed.Add(relative);
        }

        await WriteRecord(projectDirectory, record, ct);
        return new InstallReport(installed, kept);
    }

    /// <summary>
    /// Brings the project's templates to this version. A file nobody changed since it was installed is replaced; a
    /// file someone changed is kept, and the new version is written next to it as .new for them to merge. A missing
    /// file is added. Setup documents someone filled in are kept as they are.
    /// </summary>
    public static async Task<UpdateReport> Update(string projectDirectory, IReadOnlyList<AgentProfile> agents, CancellationToken ct)
    {
        var record = await ReadRecord(projectDirectory, ct);
        List<string> added = [], updated = [], changed = [], unknown = [], filledIn = [];
        var upToDate = 0;

        foreach (var template in Templates)
        foreach (var relative in TargetPaths(template, agents))
        {
            var target = Path.Combine(projectDirectory, relative);
            var content = ReadTemplate(template);
            var wanted = Fingerprint(content);
            var newVersion = target + NewVersionExtension;

            if (!File.Exists(target))
            {
                await Write(target, content, ct);
                record[Key(relative)] = wanted;
                added.Add(relative);
                continue;
            }

            var current = Fingerprint(await File.ReadAllBytesAsync(target, ct));
            if (current == wanted)
            {
                record[Key(relative)] = wanted;
                upToDate++;
                DeleteIfPresent(newVersion); // a .new left from an earlier update is no longer needed
                continue;
            }

            if (record.TryGetValue(Key(relative), out var installedAs) && installedAs == current)
            {
                await Write(target, content, ct); // nobody touched it: take the new version
                record[Key(relative)] = wanted;
                updated.Add(relative);
                DeleteIfPresent(newVersion);
                continue;
            }

            if (template.StartsWith("docs/", StringComparison.Ordinal))
            {
                filledIn.Add(relative); // the user's own document now; the template only started it
                continue;
            }

            await Write(newVersion, content, ct);
            (installedAs is null ? unknown : changed).Add(relative);
        }

        await WriteRecord(projectDirectory, record, ct);
        return new UpdateReport(added, updated, upToDate, changed, unknown, filledIn);
    }

    /// <summary>
    /// SHA-256 of the content with line endings made the same, so a checkout that turns \n into \r\n (git's autocrlf)
    /// does not look like a change.
    /// </summary>
    internal static string Fingerprint(byte[] content)
    {
        var text = Encoding.UTF8.GetString(content).Replace("\r\n", "\n", StringComparison.Ordinal);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static string Key(string relative) => relative.Replace('\\', '/');

    private static byte[] ReadTemplate(string template)
    {
        using var stream = typeof(TemplateInstaller).Assembly.GetManifestResourceStream(Prefix + template)
            ?? typeof(TemplateInstaller).Assembly.GetManifestResourceNames()
                .Where(n => n.Replace('\\', '/') == Prefix + template)
                .Select(n => typeof(TemplateInstaller).Assembly.GetManifestResourceStream(n))
                .First()!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static async Task Write(string path, byte[] content, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, ct);
    }

    private static void DeleteIfPresent(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }

    /// <summary>The AI agents this project uses, as recorded; Claude Code when none is recorded (projects before 0.17).</summary>
    public static async Task<IReadOnlyList<AgentProfile>> ReadAgents(string projectDirectory, CancellationToken ct) =>
        (await ReadAgentNames(projectDirectory, ct)).Select(n => AgentProfile.All[n]).ToList();

    /// <summary>Records the AI agents this project uses, with the ones it already had.</summary>
    public static async Task<IReadOnlyList<AgentProfile>> AddAgents(string projectDirectory, IReadOnlyList<AgentProfile> agents, CancellationToken ct)
    {
        var path = Path.Combine(projectDirectory, RecordFile);
        var root = File.Exists(path) ? TryParse(await File.ReadAllTextAsync(path, ct)) ?? new JsonObject() : new JsonObject();
        var names = (await ReadAgentNames(projectDirectory, ct, recordedOnly: true))
            .Concat(agents.Select(a => a.Name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        root["agents"] = new JsonArray(names.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray());
        root["files"] ??= new JsonObject();
        await File.WriteAllTextAsync(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n", ct);
        return names.Select(n => AgentProfile.All[n]).ToList();
    }

    private const string CodeKey = "code";

    /// <summary>Where the code is, when FDD works from a folder of its own (see <see cref="CodeFolder"/>); else null.</summary>
    public static async Task<string?> ReadCodeFolder(string projectDirectory, CancellationToken ct)
    {
        var path = Path.Combine(projectDirectory, RecordFile);
        return File.Exists(path) ? TryParse(await File.ReadAllTextAsync(path, ct))?[CodeKey]?.GetValue<string>() : null;
    }

    public static async Task WriteCodeFolder(string projectDirectory, string code, CancellationToken ct)
    {
        var path = Path.Combine(projectDirectory, RecordFile);
        var root = File.Exists(path) ? TryParse(await File.ReadAllTextAsync(path, ct)) ?? new JsonObject() : new JsonObject();
        root[CodeKey] = code;
        await File.WriteAllTextAsync(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n", ct);
    }

    /// <summary>Copies the record to the codebase, without the code folder: the files are there now. Keeps one that exists.</summary>
    public static async Task CopyRecord(string fromDirectory, string toDirectory, CancellationToken ct)
    {
        var target = Path.Combine(toDirectory, RecordFile);
        if (File.Exists(target) || TryParse(await File.ReadAllTextAsync(Path.Combine(fromDirectory, RecordFile), ct)) is not { } root)
            return;
        root.Remove(CodeKey);
        await File.WriteAllTextAsync(target, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n", ct);
    }

    private static async Task<IReadOnlyList<string>> ReadAgentNames(string projectDirectory, CancellationToken ct, bool recordedOnly = false)
    {
        var path = Path.Combine(projectDirectory, RecordFile);
        var recorded = File.Exists(path)
            ? (TryParse(await File.ReadAllTextAsync(path, ct))?["agents"] as JsonArray)?
                .Select(a => a?.GetValue<string>()).OfType<string>().Where(AgentProfile.All.ContainsKey).ToList()
            : null;
        return recorded is { Count: > 0 } ? recorded : recordedOnly ? [] : [AgentProfile.Default];
    }

    private static JsonObject? TryParse(string text)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<Dictionary<string, string>> ReadRecord(string projectDirectory, CancellationToken ct)
    {
        var path = Path.Combine(projectDirectory, RecordFile);
        if (!File.Exists(path))
            return new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var files = JsonNode.Parse(await File.ReadAllTextAsync(path, ct))?["files"]?.AsObject();
            return files?.Where(f => f.Value is not null).ToDictionary(f => f.Key, f => f.Value!.GetValue<string>(), StringComparer.Ordinal)
                ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal); // unreadable: treat every file as unknown, never as untouched
        }
    }

    private static async Task WriteRecord(string projectDirectory, Dictionary<string, string> record, CancellationToken ct)
    {
        var agents = await ReadAgentNames(projectDirectory, ct);
        var code = await ReadCodeFolder(projectDirectory, ct);
        var root = new JsonObject
        {
            ["about"] = "What fdd installed, as a fingerprint per file, so `fdd skills --update` replaces only files nobody changed. Commit it with the skill files.",
            ["agents"] = new JsonArray(agents.Select(a => (JsonNode?)JsonValue.Create(a)).ToArray()),
            ["files"] = new JsonObject(record.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => KeyValuePair.Create(r.Key, (JsonNode?)JsonValue.Create(r.Value)))),
        };
        if (code is not null)
            root[CodeKey] = code;
        await File.WriteAllTextAsync(Path.Combine(projectDirectory, RecordFile),
            root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n", ct);
    }
}
