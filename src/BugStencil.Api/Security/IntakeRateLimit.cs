using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using BugStencil.Api.Errors;
using BugStencil.Application.Errors;
using Microsoft.AspNetCore.RateLimiting;

namespace BugStencil.Api.Security;

/// <summary>Ten submissions per minute for each link, counted separately by each running instance.</summary>
internal static class IntakeRateLimit
{
    public const string Policy = "intake";
    public const int PermitsPerWindow = 10;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static void Configure(RateLimiterOptions options)
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy(Policy, context => RateLimitPartition.GetFixedWindowLimiter(
            PartitionKey(context.Request.RouteValues["token"]?.ToString()),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = PermitsPerWindow, Window = Window, QueueLimit = 0 }));

        options.OnRejected = async (context, cancellationToken) =>
        {
            var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : Window;
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(Math.Max(1, wait.TotalSeconds))).ToString(System.Globalization.CultureInfo.InvariantCulture);
            await Problems.WriteAsync(
                context.HttpContext, StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimited,
                "Too many reports were sent with this link. Wait a moment and try again.");
        };
    }

    /// <summary>A hash, so the limiter never keeps raw link tokens in memory.</summary>
    private static string PartitionKey(string? token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token ?? string.Empty)));
}
