using Fdd.Core.Persistence.Versions;

namespace Fdd.Mcp.Hosting;

/// <summary>
/// `fdd-mcp install-runtime`: copies this server to a folder of its own version, from where .mcp.json starts it.
/// A running server then never locks the installed dotnet tool, so an upgrade or a downgrade of the tool works while
/// Claude Code sessions are open. Each open session keeps its version until it starts again.
/// </summary>
internal static class RuntimeCopy
{
    public const string CompleteMarker = ".complete";
    public const string Entry = "fdd-mcp.dll";

    public static async Task<int> Run(string[] args)
    {
        var root = args is ["--root", var given, ..] ? given : DefaultRoot;
        try
        {
            var entry = Install(AppContext.BaseDirectory, root, FddVersion.Current);
            // Read by fdd update and fdd init: one key=value pair on each line.
            await Console.Out.WriteLineAsync($"version={FddVersion.Current}");
            await Console.Out.WriteLineAsync($"entry={entry}");
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync($"fdd-mcp install-runtime: {e.Message}");
            return 1;
        }
    }

    /// <summary>The runtime folders' parent: next to the local databases.</summary>
    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "fdd", "runtime");

    /// <summary>
    /// Copies <paramref name="source"/> to root/version and returns the path of the server's entry dll. A folder that
    /// is already complete is used as it is. The copy goes to a temporary folder first and is renamed when complete,
    /// so a stopped copy never looks complete.
    /// </summary>
    public static string Install(string source, string root, string version)
    {
        var target = Path.Combine(root, version);
        if (File.Exists(Path.Combine(target, CompleteMarker)))
            return Path.Combine(target, Entry);

        Directory.CreateDirectory(root);
        var temporary = Path.Combine(root, $".{version}-{Guid.NewGuid():N}");
        CopyFolder(source, temporary);
        File.WriteAllText(Path.Combine(temporary, CompleteMarker), version);
        if (Directory.Exists(target))
            Directory.Delete(target, recursive: true); // an incomplete copy from an earlier attempt
        Directory.Move(temporary, target);
        return Path.Combine(target, Entry);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        foreach (var folder in Directory.GetDirectories(source))
            CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
    }
}
