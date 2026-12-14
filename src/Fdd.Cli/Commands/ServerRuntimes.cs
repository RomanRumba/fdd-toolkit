using System.Diagnostics;
using System.Text.Json;

namespace Fdd.Cli.Commands;

/// <summary>A copy of the fdd-mcp server in a folder of its own version: what .mcp.json starts.</summary>
internal sealed record ServerRuntime(string Version, string Entry);

/// <summary>
/// The server copies in DataRoot\runtime: installs them from the fdd-mcp tool, remembers which project starts which
/// copy, and deletes the copies that no project uses and no running session holds.
/// </summary>
internal static class ServerRuntimes
{
    private const string RegistryFile = "projects.json";

    public static string Root(CliEnvironment env) => Path.Combine(env.DataRoot, "runtime");

    /// <summary>Asks the installed fdd-mcp tool to copy itself to Root; null and a problem when that does not work.</summary>
    public static async Task<(ServerRuntime? Runtime, string? Problem)> InstallAsync(CliEnvironment env, CancellationToken ct)
    {
        if (env.RuntimeInstaller is { } installer)
            return await installer(Root(env), ct);
        if (env.FindOnPath(InitCommand.ServerCommand) is not { } tool)
            return (null, "The fdd-mcp tool is not installed. Install it: dotnet tool install -g Fdd.Toolkit.Server");

        try
        {
            using var process = Process.Start(new ProcessStartInfo(tool, ["install-runtime", "--root", Root(env)])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            })!;
            var output = await process.StandardOutput.ReadToEndAsync(ct);
            var error = await process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            var values = output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
            if (process.ExitCode == 0 && values.TryGetValue("version", out var version) && values.TryGetValue("entry", out var entry))
                return (new ServerRuntime(version, entry), null);
            // A server older than 0.16.0 does not know install-runtime: it fails to start for want of --db.
            return (null, $"The installed fdd-mcp cannot copy itself ({error.Trim()}). Install fdd-mcp at the same version as fdd.");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return (null, $"Could not start {tool}: {e.Message}");
        }
    }

    /// <summary>Remembers that <paramref name="projectDirectory"/> starts <paramref name="entry"/> (null: no copy).</summary>
    public static void Register(CliEnvironment env, string projectDirectory, string? entry)
    {
        var registry = Read(env);
        if (entry is null)
            registry.Remove(projectDirectory);
        else
            registry[projectDirectory] = entry;
        Directory.CreateDirectory(Root(env));
        File.WriteAllText(Path.Combine(Root(env), RegistryFile), JsonSerializer.Serialize(registry, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>What a clean-up found for one old copy.</summary>
    internal sealed record OldRuntime(string Version, bool Deleted, IReadOnlyList<string> UsedBy, bool InUse);

    /// <summary>
    /// Deletes every copy that no registered project starts. A copy that a running server holds cannot be deleted:
    /// it is reported as in use, and the next clean-up tries again.
    /// </summary>
    public static IReadOnlyList<OldRuntime> CleanUp(CliEnvironment env, string keepEntry)
    {
        var root = Root(env);
        if (!Directory.Exists(root))
            return [];
        var registry = Read(env);
        // A project whose .mcp.json no longer starts its registered copy does not hold that copy.
        foreach (var (project, entry) in registry.ToList())
            if (!string.Equals(new McpJsonFile(project).ReadRuntimeEntrySafe(), entry, StringComparison.OrdinalIgnoreCase))
                registry.Remove(project);

        var results = new List<OldRuntime>();
        foreach (var folder in Directory.GetDirectories(root))
        {
            var name = Path.GetFileName(folder);
            if (SameFolder(folder, keepEntry))
                continue;
            if (name.StartsWith('.'))
            {
                // A copy that stopped before it was complete.
                if (Directory.GetCreationTimeUtc(folder) < DateTime.UtcNow.AddHours(-1))
                    TryDelete(folder);
                continue;
            }
            var users = registry.Where(r => SameFolder(folder, r.Value)).Select(r => r.Key).ToList();
            if (users.Count > 0)
            {
                results.Add(new OldRuntime(name, false, users, false));
                continue;
            }
            var deleted = TryDelete(folder);
            results.Add(new OldRuntime(name, deleted, [], !deleted));
        }
        File.WriteAllText(Path.Combine(root, RegistryFile), JsonSerializer.Serialize(registry, new JsonSerializerOptions { WriteIndented = true }));
        return results;
    }

    private static bool SameFolder(string folder, string entry) =>
        string.Equals(Path.GetFullPath(folder), Path.GetDirectoryName(Path.GetFullPath(entry)), StringComparison.OrdinalIgnoreCase);

    private static bool TryDelete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // a running server holds its files (Windows)
        }
    }

    private static Dictionary<string, string> Read(CliEnvironment env)
    {
        var file = Path.Combine(Root(env), RegistryFile);
        if (!File.Exists(file))
            return new(StringComparer.OrdinalIgnoreCase);
        try
        {
            return new(JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static string? ReadRuntimeEntrySafe(this McpJsonFile file)
    {
        try
        {
            return file.ReadRuntimeEntry();
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
