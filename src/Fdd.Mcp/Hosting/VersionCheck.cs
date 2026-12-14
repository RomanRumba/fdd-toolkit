using Fdd.Core.Persistence.Versions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Fdd.Mcp.Hosting;

/// <summary>
/// Team mode: a project's skills are for one toolkit version, and .mcp.json says which (X-Fdd-Version, written by
/// fdd join and fdd update). When it is another major.minor version than the server's, the tools the skills call
/// may not exist or may work differently, so the server refuses the request and says how to fix it.
/// A client that does not send the header (set up before 0.16.0) is not checked.
/// </summary>
internal static class VersionCheck
{
    public const string Header = "X-Fdd-Version";

    public static void UseVersionCheck(this WebApplication app) =>
        app.Use(async (http, next) =>
        {
            if (http.Request.Headers.TryGetValue(Header, out var sent) && sent.ToString() is { Length: > 0 } client
                && Problem(client, FddVersion.Current) is { } problem)
            {
                http.Response.StatusCode = StatusCodes.Status409Conflict;
                await http.Response.WriteAsJsonAsync(new { error = problem });
                return;
            }
            await next(http);
        });

    /// <summary>Null when the two versions work together (same major.minor); otherwise what to do.</summary>
    public static string? Problem(string client, string server) =>
        FddVersion.MajorMinor(client) == FddVersion.MajorMinor(server)
            ? null
            : $"This project uses FDD Toolkit {client}, and the team server runs {server}. " +
              $"Install fdd {server} and run fdd update in the project, or ask your admin to upgrade the server to {client}.";
}
