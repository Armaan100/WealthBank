namespace WealthBank.Api.Middleware;

/// <summary>
/// AUTH-09's actual enforcement: "must change password on first login"
/// would otherwise just be a UI suggestion the account could ignore
/// forever by never opening that one frontend page. This blocks every
/// request from an authenticated user whose token carries
/// must_change_password=true, except the handful of endpoints that are
/// either how they escape the lock (change-password) or must always work
/// regardless (refresh/logout/me). Reads the flag from the JWT claim set
/// at login (see JwtTokenGenerator), so this costs no extra database call
/// per request.
/// </summary>
public sealed class MustChangePasswordMiddleware(RequestDelegate next)
{
    private static readonly string[] AllowedPaths =
    [
        "/api/auth/change-password",
        "/api/auth/refresh",
        "/api/auth/logout",
        "/api/auth/me",
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        var mustChangePassword = context.User.FindFirst("must_change_password")?.Value == "true";
        if (mustChangePassword && !AllowedPaths.Any(path => context.Request.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new
            {
                type = "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                title = "You must change your password before continuing.",
                status = StatusCodes.Status403Forbidden,
            });
            return;
        }

        await next(context);
    }
}
