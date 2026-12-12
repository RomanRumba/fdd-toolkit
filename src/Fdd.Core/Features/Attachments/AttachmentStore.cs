using Fdd.Core.Abstractions;
using Fdd.Core.Domain.Integrations;
using Fdd.Core.Domain.WorkItems;
using Fdd.Core.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fdd.Core.Features.Attachments;

/// <summary>
/// Where attachment files go: the project's file-share connection, whose base is a local folder or a network share
/// (e.g. C:\fdd\attachments or \\fileserver\fdd). The server only decides the path and keeps the record; the agent
/// copies and deletes the files, since in team mode the server cannot reach anyone's machine.
/// </summary>
internal static class AttachmentStore
{
    /// <summary>Statuses whose record is archived: nothing is attached to them anymore.</summary>
    public static readonly IReadOnlySet<WorkItemStatus> Closed =
        new HashSet<WorkItemStatus> { WorkItemStatus.Completed, WorkItemStatus.Rejected, WorkItemStatus.Cancelled };

    /// <summary>The file-share connection to use: the one named, or the project's only one.</summary>
    public static async Task<Result<ExternalConnection>> ConnectionAsync(FddDbContext db, Guid projectId, string? name, CancellationToken ct)
    {
        var shares = await db.ExternalConnections.AsNoTracking()
            .Where(c => c.ProjectId == projectId && c.ServiceType == ServiceTypes.FileShare)
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(name))
        {
            return shares.FirstOrDefault(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) is { } named
                ? named
                : Error.NotFound($"No file-share connection named \"{name}\". File shares: {Names(shares)}.");
        }
        return shares.Count switch
        {
            0 => Error.NotFound(
                "No attachments folder is set up. An admin adds one in a terminal: " +
                "fdd connection add --name attachments --type file-share --url <folder or \\\\server\\share> --auth none"),
            1 => shares[0],
            _ => Error.Invalid($"Several file shares are set up; name one: {Names(shares)}."),
        };
    }

    /// <summary>A file name that is safe in any folder: no path, no characters Windows or Linux refuse.</summary>
    public static string SafeFileName(string fileName)
    {
        // Split by hand: Path.GetFileName on Windows would take "a:b.png" for a drive and drop "a:".
        var name = fileName.Replace('\\', '/').Split('/')[^1].Trim();
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '|', '?', '*']).ToHashSet();
        name = new string(name.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim('.', ' ');
        return name.Length > 120 ? name[^120..] : name;
    }

    /// <summary>The full path, in the style of the share's own path (backslashes for \\server\share and C:\).</summary>
    public static string FullPath(string baseFolder, string location)
    {
        var separator = baseFolder.Contains('\\') ? '\\' : '/';
        return baseFolder.TrimEnd('\\', '/') + separator + location.Replace('/', separator);
    }

    /// <summary>Whether the server itself sees the file; null when it cannot see the share at all (usual in team mode).</summary>
    public static bool? OnDisk(string baseFolder, string fullPath)
    {
        try
        {
            return Directory.Exists(baseFolder) ? File.Exists(fullPath) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public static string GuessContentType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        ".pdf" => "application/pdf",
        ".txt" or ".log" => "text/plain",
        ".md" => "text/markdown",
        ".json" => "application/json",
        ".csv" => "text/csv",
        ".zip" => "application/zip",
        ".mp4" => "video/mp4",
        ".har" => "application/json",
        _ => "application/octet-stream",
    };

    private static string Names(IEnumerable<ExternalConnection> shares) => string.Join(", ", shares.Select(s => s.Name));
}
