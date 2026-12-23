using Fdd.Core.Persistence.Versions;

namespace Fdd.Cli.Commands;

/// <summary>
/// How a user installs fdd and fdd-mcp: with the install script of the GitHub releases. The tools are not on NuGet.
/// </summary>
internal static class InstallAdvice
{
    private const string Repository = "https://github.com/RomanRumba/fdd-toolkit";
    private const string Scripts = "https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts";

    /// <summary>The first release with files to download; older versions are built from the source.</summary>
    private static readonly Version FirstDownload = new(0, 16, 0);

    /// <summary>The command that installs the latest release, or <paramref name="version"/>, on this system.</summary>
    public static string Command(string? version = null, bool? windows = null) =>
        (windows ?? OperatingSystem.IsWindows(), version) switch
        {
            (true, null) => $"irm {Scripts}/install.ps1 | iex",
            (true, _) => $"& ([scriptblock]::Create((irm {Scripts}/install.ps1))) -Version {version}",
            (false, null) => $"curl -fsSL {Scripts}/install.sh | sh",
            (false, _) => $"curl -fsSL {Scripts}/install.sh | sh -s -- {version}",
        };

    /// <summary>The lines that tell how to install one older version.</summary>
    public static string ForVersion(string version) =>
        !version.Contains('-') && Version.TryParse(FddVersion.Release(version), out var release) && release >= FirstDownload
            ? $"""
              Next, install {version} (not every version was published: see {Repository}/releases):
                {Command(version)}
              """
            : $"""
              Next, install {version}. It has no files to download, so build it from the source:
                {Repository}#upgrade-and-downgrade
              """;
}
