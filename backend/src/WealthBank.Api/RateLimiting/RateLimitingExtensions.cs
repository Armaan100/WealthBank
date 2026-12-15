using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace WealthBank.Api.RateLimiting;

/// <summary>
/// Hardening phase (docs/02-architecture.md §9's roadmap, week 12): a
/// global per-IP ceiling against generic abuse/scraping, plus tighter,
/// named policies on the endpoint groups that are actually dangerous to
/// leave uncapped - credential/token guessing, mass account creation,
/// email-bombing via our own SMTP sender, and the two external services we
/// pay for per call (OpenRouter, S3 uploads + malware scanning). Every
/// policy fails fast with 429 (QueueLimit 0) rather than queueing - a
/// client should back off and retry, not wait in line.
/// </summary>
public static class RateLimitingExtensions
{
    public const string AuthPolicy = "auth";
    public const string RegisterPolicy = "register";
    public const string EmailPolicy = "email";
    public const string AiPolicy = "ai";
    public const string UploadPolicy = "upload";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
                }

                context.HttpContext.Response.ContentType = "application/problem+json";
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new
                    {
                        type = "https://tools.ietf.org/html/rfc9110#section-15.5.29",
                        title = "Too many requests. Please try again later.",
                        status = StatusCodes.Status429TooManyRequests,
                    },
                    cancellationToken);
            };

            // Baseline DoS protection for every request, on top of whatever
            // tighter named policy an endpoint also carries - 100 req/min
            // per client is generous for a real user, tight for a scraper
            // or a credential-stuffing script hitting many routes.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(GetIpPartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 100,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            // AUTH-04/AUTH-05: login/refresh/confirm/reset/change-password -
            // brute-forcing a password or guessing a token. Identity's own
            // lockout (5 failed attempts/15min) is PER ACCOUNT; this is PER
            // IP, so it also blunts credential stuffing across many
            // different accounts from the same source.
            options.AddPolicy(AuthPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(GetIpPartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            // AUTH-01: registration itself, separate from "auth" above and
            // capped much lower - each call creates a real account AND
            // sends a verification email (see EmailPolicy's comment on why
            // that matters).
            options.AddPolicy(RegisterPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(GetIpPartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromHours(1),
                    QueueLimit = 0,
                }));

            // AUTH-06/AUTH-10: resend-verification and forgot-password both
            // (a) send a real email through our own SMTP sender - uncapped,
            // this is a free email-bombing tool against any address someone
            // types in, and (b) are the two endpoints AUTH-05/06/10's own
            // "always 202, never reveal whether the email exists" design
            // was built specifically to resist enumeration on - a tight
            // per-IP cap is the other half of that defence.
            options.AddPolicy(EmailPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(GetIpPartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 3,
                    Window = TimeSpan.FromHours(1),
                    QueueLimit = 0,
                }));

            // AI-07: OpenRouter is a real, metered (even if currently free)
            // external call with its own provider-side rate limits -
            // partitioned by USER, not IP, since many agents can share one
            // office IP and shouldn't throttle each other.
            options.AddPolicy(AiPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(GetUserPartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            // FILE-01..05: document uploads - S3 PUT + malware scan per
            // call, also partitioned by user rather than IP for the same
            // shared-office reason as AiPolicy.
            options.AddPolicy(UploadPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(GetUserPartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });

        return services;
    }

    // Correct only for a direct connection (true locally). Behind a real
    // load balancer (AWS ALB/CloudFront - see explain/02, Phase 8) this
    // would see the LB's own IP for every request unless forwarded-header
    // handling (UseForwardedHeaders, with the LB's address/network
    // explicitly trusted) is configured during the deploy phase - not done
    // yet, since we don't have real AWS infra to read those values from.
    private static string GetIpPartitionKey(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static string GetUserPartitionKey(HttpContext httpContext) =>
        httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? GetIpPartitionKey(httpContext);
}
