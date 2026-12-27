using System.Reflection;

namespace Fdd.Core.Persistence.Versions;

/// <summary>The toolkit's version, and the last migration of each release.</summary>
public static class FddVersion
{
    /// <summary>
    /// The running toolkit's version, for example 0.16.0 or 0.16.0-dev.20261214153000. All the toolkit's packages
    /// share one version (Directory.Build.props).
    /// </summary>
    public static string Current { get; } =
        typeof(FddVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    /// <summary>
    /// The name of the last migration of each release (without the timestamp, which differs for each database type), so a newer toolkit can bring a database back to an older release even when
    /// that release never used the database. Add a row for each release; releases before 0.16.0 did not record
    /// versions in the database, so their rows are the only way to find them.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Releases { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["0.15.0"] = "AgentPeople",
        ["0.16.0"] = "ToolkitVersions",
        ["0.17.0"] = "ToolkitVersions",
        ["0.18.0"] = "Visions",
        ["0.19.0"] = "PanelReview",
        ["0.20.0"] = "PanelReview",
        ["0.21.0"] = "PanelExperts",
        ["0.22.0"] = "AsBuilt",
        ["0.23.0"] = "HandOffState",
    };

    /// <summary>"0.16" from "0.16.0-dev.1": the part two versions must share to work together.</summary>
    public static string MajorMinor(string version)
    {
        var parts = version.Split('-')[0].Split('.');
        return parts.Length >= 2 ? $"{parts[0]}.{parts[1]}" : version;
    }

    /// <summary>A version without the prerelease part: 0.16.0 from 0.16.0-dev.1.</summary>
    public static string Release(string version) => version.Split('-')[0];
}
