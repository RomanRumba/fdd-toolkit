using System.Globalization;
using System.Threading.RateLimiting;
using Fdd.Mcp.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fdd.Mcp.Hosting;

/// <summary>
/// Limits that keep one person's agent from overloading the team server:
/// - requests per minute for each signed-in person (an agent in a loop gets 429 and a Retry-After, everyone else
///   carries on); requests without a valid token are refused by sign-in before they count;
/// - the size of one request (413 above it); a large feature document is about 100 KB.
/// Set in appsettings.json or the environment: Fdd:Limits:RequestsPerMinute (0 turns the limit off) and
/// Fdd:Limits:MaxRequestKilobytes, or Fdd__Limits__RequestsPerMinute as an environment variable.
/// </summary>
internal static class ServerLimits
{
    public const string RequestsPerMinuteKey = "Fdd:Limits:RequestsPerMinute";
    public const string MaxRequestKilobytesKey = "Fdd:Limits:MaxRequestKilobytes";
    public const int DefaultRequestsPerMinute = 600;
    public const int DefaultMaxRequestKilobytes = 4096;

    public sealed record Settings(int RequestsPerMinute, long MaxRequestBytes);

    public static Settings Read(IConfiguration config)
    {
        static int Number(string? text, int fallback) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0 ? n : fallback;
        return new Settings(
            Number(config[RequestsPerMinuteKey], DefaultRequestsPerMinute),
            Number(config[MaxRequestKilobytesKey], DefaultMaxRequestKilobytes) * 1024L);
    }

    public static IServiceCollection AddServerLimits(this IServiceCollection services, Settings settings)
    {
        services.AddSingleton(settings);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                settings.RequestsPerMinute > 0 && http.User.FindFirst(TokenAuthentication.PersonClaim)?.Value is { } person
                    ? RateLimitPartition.GetSlidingWindowLimiter(person, _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = settings.RequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 6,
                        QueueLimit = 0,
                    })
                    : RateLimitPartition.GetNoLimiter("not signed in"));
            options.OnRejected = async (context, ct) =>
            {
                var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : TimeSpan.FromSeconds(10);
                var seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
                context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                await context.HttpContext.Response.WriteAsJsonAsync(new
                {
                    error = $"Too many requests: at most {settings.RequestsPerMinute} a minute for each person. Try again in {seconds} s.",
                }, ct);
            };
        });
        return services;
    }

    /// <summary>Before sign-in: refuses a request that is too large. After sign-in: counts requests per person.</summary>
    public static void UseRequestSizeLimit(this WebApplication app, Settings settings) =>
        app.Use(async (http, next) =>
        {
            if (http.Request.ContentLength > settings.MaxRequestBytes)
            {
                http.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                await http.Response.WriteAsJsonAsync(new { error = $"The request is larger than {settings.MaxRequestBytes / 1024} KB." });
                return;
            }
            // Also for requests without a length (chunked): the server stops reading at the limit.
            if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
                size.MaxRequestBodySize = settings.MaxRequestBytes;
            await next(http);
        });
}
