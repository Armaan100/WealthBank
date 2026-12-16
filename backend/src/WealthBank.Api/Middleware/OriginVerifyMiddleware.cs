using Microsoft.Extensions.Options;
using WealthBank.Infrastructure.Security;

namespace WealthBank.Api.Middleware;

/// <summary>
/// AWS only (see explain/02, Phase 8). sg-web's prefix list allows traffic
/// from ANY CloudFront distribution, not just ours - this middleware proves
/// the request came through OUR distribution specifically, by checking the
/// secret header only our CloudFront is configured to attach. A no-op
/// locally/in any environment where OriginVerifySecret isn't configured.
/// </summary>
public sealed class OriginVerifyMiddleware(RequestDelegate next, IOptions<SecurityOptions> options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var expectedSecret = options.Value.OriginVerifySecret;
        if (string.IsNullOrEmpty(expectedSecret))
        {
            await next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue("X-Origin-Verify", out var actualSecret) ||
            actualSecret != expectedSecret)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                type = "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                title = "Direct access to this server is not allowed.",
                status = StatusCodes.Status403Forbidden,
            });
            return;
        }

        await next(context);
    }
}
