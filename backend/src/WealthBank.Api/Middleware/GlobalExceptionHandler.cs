using Microsoft.AspNetCore.Diagnostics;

namespace WealthBank.Api.Middleware;

/// <summary>
/// Catches every unhandled exception anywhere in the pipeline and turns it into a
/// consistent RFC 7807 ProblemDetails response. The client never sees a raw stack
/// trace or an exception message - that's a security leak (it can reveal internal
/// paths, SQL, etc.), the same reason you'd never return error.message to a client
/// in an Express 500 handler.
///
/// This is also the ONE place, going forward, that maps an exception type to an
/// HTTP status code. As the Application/Domain layers grow custom exceptions
/// (NotFoundException -> 404, ForbiddenException -> 403, BusinessRuleException -> 422,
/// etc.), each one gets a branch here. For now there are no custom exceptions yet,
/// so everything falls through to a generic 500.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        logger.LogError(
            exception,
            "Unhandled exception while processing {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Detail = "Please contact support if the problem persists.",
            },
        });
    }
}
