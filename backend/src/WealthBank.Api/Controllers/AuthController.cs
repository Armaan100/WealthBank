using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WealthBank.Api.RateLimiting;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Auth;

namespace WealthBank.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IIdentityService identityService,
    IValidator<RegisterCustomerRequest> registerValidator,
    IValidator<LoginRequest> loginValidator,
    IValidator<ConfirmEmailRequest> confirmEmailValidator,
    IValidator<ResendVerificationRequest> resendVerificationValidator,
    IValidator<ForgotPasswordRequest> forgotPasswordValidator,
    IValidator<ResetPasswordRequest> resetPasswordValidator,
    IValidator<ChangePasswordRequest> changePasswordValidator,
    IWebHostEnvironment environment) : ControllerBase
{
    private const string RefreshTokenCookieName = "refreshToken";

    /// <summary>
    /// AUTH-01/AUTH-02: creates a new customer account. Anonymous - there's
    /// no one logged in yet, by definition. Validation errors and business
    /// failures (e.g. duplicate email) both come back as the SAME RFC 7807
    /// shape (ValidationProblemDetails) that GlobalExceptionHandler uses for
    /// 500s - one consistent error contract for the frontend to handle,
    /// whether the failure is "expected" or "unexpected".
    /// </summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.RegisterPolicy)]
    public async Task<IActionResult> Register(
        [FromBody] RegisterCustomerRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await registerValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await identityService.RegisterCustomerAsync(
            request.Email,
            request.Password,
            request.FullName,
            request.MobileNumber,
            cancellationToken);

        if (!outcome.Succeeded)
        {
            foreach (var error in outcome.Errors)
            {
                // string.Empty key: these are account-level failures (e.g.
                // "email already registered"), not tied to one specific field.
                ModelState.AddModelError(string.Empty, error);
            }

            return ValidationProblem(ModelState);
        }

        return CreatedAtAction(
            nameof(Register),
            new { outcome.UserId },
            new { userId = outcome.UserId, email = request.Email });
    }

    /// <summary>
    /// AUTH-04/AUTH-05: verifies credentials, issues a 15-minute access
    /// token in the response body and a 7-day refresh token as an HttpOnly
    /// cookie (never readable by JS - that's what keeps it safe from XSS;
    /// the access token lives only in memory on the frontend, never
    /// localStorage - see explain/02 and AuthContext on the frontend side).
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var validation = await loginValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await identityService.LoginAsync(request.Email, request.Password, cancellationToken);
        if (!outcome.Succeeded)
        {
            // AUTH-05: this exact same response, whether the email doesn't
            // exist, the password was wrong, or the account is locked out -
            // see LoginOutcome.Failure's doc comment for why.
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Invalid email or password.");
        }

        SetRefreshTokenCookie(outcome.RawRefreshToken!, outcome.RefreshTokenExpiresAtUtc!.Value);

        return Ok(new
        {
            accessToken = outcome.AccessToken!.Value,
            expiresAtUtc = outcome.AccessToken.ExpiresAtUtc,
            user = outcome.User,
        });
    }

    /// <summary>
    /// AUTH-04: exchanges the refresh cookie for a new access token AND a
    /// new, rotated refresh cookie. Called by the frontend automatically
    /// when an API call comes back 401 (access token expired), and once on
    /// page load to restore a session after a refresh - see the sequence
    /// diagram in docs/02-architecture.md, section 7.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        var rawRefreshToken = Request.Cookies[RefreshTokenCookieName];
        if (string.IsNullOrEmpty(rawRefreshToken))
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "No refresh token present.");
        }

        var outcome = await identityService.RefreshAsync(rawRefreshToken, cancellationToken);
        if (!outcome.Succeeded)
        {
            // The cookie is dead (expired, already used, or part of a
            // revoked family) - clear it so the frontend doesn't keep
            // resending a token that will never work again.
            Response.Cookies.Delete(RefreshTokenCookieName);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Session expired. Please log in again.");
        }

        SetRefreshTokenCookie(outcome.RawRefreshToken!, outcome.RefreshTokenExpiresAtUtc!.Value);

        return Ok(new
        {
            accessToken = outcome.AccessToken!.Value,
            expiresAtUtc = outcome.AccessToken.ExpiresAtUtc,
        });
    }

    /// <summary>AUTH-07: revokes this one refresh token. Other devices/sessions stay logged in.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var rawRefreshToken = Request.Cookies[RefreshTokenCookieName];
        if (!string.IsNullOrEmpty(rawRefreshToken))
        {
            await identityService.LogoutAsync(rawRefreshToken, cancellationToken);
        }

        Response.Cookies.Delete(RefreshTokenCookieName);
        return NoContent();
    }

    /// <summary>
    /// AUTH-03: confirms the email address using the link the customer
    /// clicked. Called by the frontend's /verify-email page, which reads
    /// userId/token from the URL's query string and POSTs them here -
    /// the LINK itself points at the SPA, not directly at this API.
    /// </summary>
    [HttpPost("confirm-email")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> ConfirmEmail(
        [FromBody] ConfirmEmailRequest request, CancellationToken cancellationToken)
    {
        var validation = await confirmEmailValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await identityService.ConfirmEmailAsync(request.UserId, request.Token, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>
    /// AUTH-10: always responds the same way regardless of what actually
    /// happened (unknown email, already verified, or a fresh link really
    /// was sent) - deliberately not revealing which, the same
    /// anti-enumeration principle as login (AUTH-05), applied here too.
    /// </summary>
    [HttpPost("resend-verification")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.EmailPolicy)]
    public async Task<IActionResult> ResendVerification(
        [FromBody] ResendVerificationRequest request, CancellationToken cancellationToken)
    {
        var validation = await resendVerificationValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        await identityService.ResendVerificationEmailAsync(request.Email, cancellationToken);

        return Accepted(new
        {
            message = "If an account with that email exists and isn't verified yet, we've sent a new link.",
        });
    }

    /// <summary>
    /// AUTH-06: same anti-enumeration contract as resend-verification -
    /// always 202, regardless of whether that email has an account.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.EmailPolicy)]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var validation = await forgotPasswordValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        await identityService.ForgotPasswordAsync(request.Email, cancellationToken);

        return Accepted(new
        {
            message = "If an account with that email exists, we've sent a password reset link.",
        });
    }

    /// <summary>
    /// AUTH-06: sets the new password. On success, every refresh token the
    /// user has is revoked (see IdentityService.ResetPasswordAsync) - every
    /// other device is signed out, so the response explicitly clears THIS
    /// request's own cookie too rather than leaving a now-dead one behind.
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var validation = await resetPasswordValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await identityService.ResetPasswordAsync(
            request.UserId, request.Token, request.NewPassword, cancellationToken);

        if (!outcome.Succeeded)
        {
            foreach (var error in outcome.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return ValidationProblem(ModelState);
        }

        Response.Cookies.Delete(RefreshTokenCookieName);

        return NoContent();
    }

    /// <summary>
    /// AUTH-09, and general self-service password changes. Requires the
    /// CURRENT password (proves account ownership without an emailed
    /// token) and returns a fresh token pair, since the old access token's
    /// must_change_password claim would otherwise keep blocking the caller
    /// via MustChangePasswordMiddleware even after a successful change.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var validation = await changePasswordValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
        var outcome = await identityService.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, cancellationToken);
        if (!outcome.Succeeded)
        {
            ModelState.AddModelError(string.Empty, "Current password is incorrect, or the new password doesn't meet the policy.");
            return ValidationProblem(ModelState);
        }

        SetRefreshTokenCookie(outcome.RawRefreshToken!, outcome.RefreshTokenExpiresAtUtc!.Value);

        return Ok(new
        {
            accessToken = outcome.AccessToken!.Value,
            expiresAtUtc = outcome.AccessToken.ExpiresAtUtc,
            user = outcome.User,
        });
    }

    /// <summary>
    /// Not in the requirements doc - added purely to prove the JWT bearer
    /// scheme actually protects something end-to-end: no/invalid token -&gt;
    /// 401 (handled entirely by the authentication middleware, no code
    /// here); valid token -&gt; 200 with the claims read back out.
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        var email = User.FindFirstValue(ClaimTypes.Email);
        var displayName = User.FindFirstValue("name");
        var roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();
        var mustChangePassword = User.FindFirstValue("must_change_password") == "true";

        // Same shape as the "user" object returned by POST /auth/login
        // (UserSummary) - "id", not "userId" - so the frontend can treat
        // both responses identically instead of needing two different
        // mapping branches for what's conceptually the same data.
        return Ok(new { id = userId, email, displayName, roles, mustChangePassword });
    }

    private void SetRefreshTokenCookie(string rawRefreshToken, DateTime expiresAtUtc)
    {
        Response.Cookies.Append(RefreshTokenCookieName, rawRefreshToken, new CookieOptions
        {
            HttpOnly = true, // never readable by JavaScript - the core XSS defence
            // Secure=true means "the BROWSER will only ever send this cookie
            // back over HTTPS". In AWS, CloudFront is the HTTPS boundary the
            // browser actually talks to (see explain/02, Phase 8), so Secure
            // must be true there. Locally there is no HTTPS anywhere in the
            // stack - browsers special-case "localhost" as an exception and
            // send Secure cookies over plain http anyway, but tools that
            // don't get that exception (curl with strict cookie jars,
            // .NET's own HttpClient/CookieContainer in our integration
            // tests) correctly refuse to. Matching Secure to the
            // environment is the honest fix, not a relaxation of the real
            // (production) security property.
            Secure = !environment.IsDevelopment(),
            // Strict locally/same-origin (the strongest CSRF defence: never sent
            // cross-site at all). The Cloudflare Pages + api.<domain> setup (see
            // explain/04-cloudflare-pivot.md) puts the frontend and API on
            // different hostnames, so the cookie must be SameSite=None there or
            // the browser won't send it on API calls at all - CORS's
            // AllowCredentials + a specific (non-wildcard) allowed origin is
            // what keeps this safe: only our own known frontend origin can read
            // the response, so no other site can abuse the cookie being sent.
            SameSite = environment.IsDevelopment() ? SameSiteMode.Strict : SameSiteMode.None,
            Path = "/api/auth", // only sent back to auth endpoints, not every API call
            Expires = expiresAtUtc,
        });
    }
}
