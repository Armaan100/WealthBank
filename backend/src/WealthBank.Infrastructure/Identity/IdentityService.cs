using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WealthBank.Application.Abstractions;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Email;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Identity;

public sealed class IdentityService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    AppDbContext dbContext,
    IJwtTokenGenerator jwtTokenGenerator,
    IEmailSender emailSender,
    IOptions<JwtOptions> jwtOptions,
    IOptions<FrontendOptions> frontendOptions,
    INotificationService notificationService,
    IAuditLogger auditLogger,
    IClock clock,
    ILogger<IdentityService> logger) : IIdentityService
{
    public async Task<RegisterOutcome> RegisterCustomerAsync(
        string email,
        string password,
        string fullName,
        string mobileNumber,
        CancellationToken cancellationToken)
    {
        // Wraps the Identity user + CustomerProfile creation in one DB
        // transaction. UserManager.CreateAsync() and AddToRoleAsync() each
        // call SaveChanges internally; without an explicit transaction, a
        // failure while creating CustomerProfile below would leave a
        // "ghost" Identity user with no business profile attached - exactly
        // the kind of half-done write a banking app can't tolerate.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var user = new ApplicationUser
        {
            Email = email,
            UserName = email, // Identity requires a UserName; email doubles as it here
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            // Expected, everyday failures (duplicate email, Identity's own
            // password-policy re-check) - not worth logging as an error.
            return RegisterOutcome.Failure(
                createResult.Errors.Select(e => e.Description).ToArray());
        }

        var roleResult = await userManager.AddToRoleAsync(user, RoleNames.Customer);
        if (!roleResult.Succeeded)
        {
            logger.LogError(
                "Failed to assign the {Role} role to a new user: {Errors}",
                RoleNames.Customer,
                string.Join("; ", roleResult.Errors.Select(e => e.Description)));
            return RegisterOutcome.Failure(["Registration could not be completed. Please try again."]);
        }

        var profile = CustomerProfile.Register(user.Id, fullName, mobileNumber, clock.UtcNow);
        dbContext.CustomerProfiles.Add(profile);
        await dbContext.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        // Deliberately OUTSIDE the transaction, and its own failure doesn't
        // fail registration: account creation is the data that matters and
        // must not depend on an email provider being up. If sending fails,
        // the customer still has an account - they just need to use
        // "resend verification" (AUTH-10), which retries the exact same send.
        await SendVerificationEmailAsync(user, cancellationToken);

        return RegisterOutcome.Success(user.Id);
    }

    public async Task<LoginOutcome> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            // AUTH-05: identical failure to "wrong password" below - never
            // reveal that this email simply doesn't have an account.
            await auditLogger.LogAsync(null, email, AuditActions.LoginFailure, "No account with this email.", cancellationToken);
            return LoginOutcome.Failure;
        }

        // CheckPasswordSignInAsync (not PasswordSignInAsync): verifies the
        // password and applies lockout tracking (AUTH-05's 5-attempts/15-min
        // policy, configured in DependencyInjection.cs) WITHOUT signing the
        // user into Identity's cookie scheme - we don't use cookies, only
        // the JWT this method goes on to issue.
        var checkResult = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!checkResult.Succeeded)
        {
            // Same generic failure whether the password was wrong OR the
            // account is now locked out - a locked-out-specific message
            // would let an attacker use repeated failed logins as an
            // oracle to discover which emails have real accounts.
            await auditLogger.LogAsync(user.Id, email, AuditActions.LoginFailure, null, cancellationToken);
            return LoginOutcome.Failure;
        }

        var roles = await userManager.GetRolesAsync(user);
        var profile = await dbContext.CustomerProfiles.SingleOrDefaultAsync(
            p => p.UserId == user.Id, cancellationToken);
        var staffProfile = profile is null
            ? await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == user.Id, cancellationToken)
            : null;

        var subject = new TokenSubject(
            user.Id, user.Email!, profile?.FullName ?? staffProfile?.FullName ?? user.Email!, roles.ToArray(), user.MustChangePassword);

        var accessToken = jwtTokenGenerator.GenerateAccessToken(subject);
        var (rawRefreshToken, refreshTokenEntity) = IssueRefreshTokenFamily(user.Id);

        dbContext.RefreshTokens.Add(refreshTokenEntity);
        await dbContext.SaveChangesAsync(cancellationToken);

        var userSummary = new UserSummary(user.Id, user.Email!, subject.DisplayName, roles.ToArray(), user.MustChangePassword);

        await auditLogger.LogAsync(user.Id, email, AuditActions.LoginSuccess, null, cancellationToken);

        return LoginOutcome.Success(accessToken, rawRefreshToken, refreshTokenEntity.ExpiresAtUtc, userSummary);
    }

    public async Task<RefreshOutcome> RefreshAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var tokenHash = Hash(rawRefreshToken);
        var existing = await dbContext.RefreshTokens.SingleOrDefaultAsync(
            t => t.TokenHash == tokenHash, cancellationToken);

        if (existing is null)
        {
            return RefreshOutcome.Failure;
        }

        var now = clock.UtcNow;

        if (!existing.IsActive(now))
        {
            // Reuse of an already-revoked (or expired) token. If it was
            // revoked (not just expired), this is the reuse-detection
            // signal described on RefreshToken: someone is presenting a
            // token that was already rotated away, which only happens if
            // it was copied/stolen. Revoke the entire family so both the
            // legitimate user and a possible attacker are forced to log in
            // again - we can't tell which one is which at this point.
            if (existing.RevokedAtUtc is not null)
            {
                await RevokeFamilyAsync(existing.FamilyId, now, cancellationToken);
                logger.LogWarning(
                    "Refresh token reuse detected for family {FamilyId} - entire family revoked.",
                    existing.FamilyId);
            }

            return RefreshOutcome.Failure;
        }

        var user = await userManager.FindByIdAsync(existing.UserId.ToString());
        if (user is null)
        {
            return RefreshOutcome.Failure;
        }

        var roles = await userManager.GetRolesAsync(user);
        var profile = await dbContext.CustomerProfiles.SingleOrDefaultAsync(
            p => p.UserId == user.Id, cancellationToken);
        var staffProfile = profile is null
            ? await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == user.Id, cancellationToken)
            : null;
        var subject = new TokenSubject(
            user.Id, user.Email!, profile?.FullName ?? staffProfile?.FullName ?? user.Email!, roles.ToArray(), user.MustChangePassword);

        var accessToken = jwtTokenGenerator.GenerateAccessToken(subject);

        var rawNextToken = GenerateRawToken();
        var nextTokenEntity = RefreshToken.IssueNextInFamily(
            existing.UserId, existing.FamilyId, Hash(rawNextToken), now, RefreshTokenLifetime);

        existing.Revoke(now, nextTokenEntity.Id);
        dbContext.RefreshTokens.Add(nextTokenEntity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return RefreshOutcome.Success(accessToken, rawNextToken, nextTokenEntity.ExpiresAtUtc);
    }

    public async Task LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var tokenHash = Hash(rawRefreshToken);
        var existing = await dbContext.RefreshTokens.SingleOrDefaultAsync(
            t => t.TokenHash == tokenHash, cancellationToken);

        // AUTH-07: revoke just this one token, not its whole family - this
        // is the user deliberately signing out, not a theft signal, so
        // other devices/sessions stay logged in.
        if (existing is not null && existing.IsActive(clock.UtcNow))
        {
            existing.Revoke(clock.UtcNow, replacedByTokenId: null);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<ConfirmEmailOutcome> ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return ConfirmEmailOutcome.Failure("Invalid verification link.");
        }

        if (user.EmailConfirmed)
        {
            // Already done - clicking an old link a second time (e.g. the
            // user double-clicked, or re-opened the email) is harmless, not
            // an error. Treat it the same as a fresh success.
            return ConfirmEmailOutcome.Success;
        }

        var result = await userManager.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
        {
            // Covers both a tampered token and a genuinely expired one
            // (Identity's token provider can't tell us which, and it
            // doesn't matter to the customer - either way, the fix is the
            // same: request a new link).
            return ConfirmEmailOutcome.Failure(
                "This verification link is invalid or has expired. Please request a new one.");
        }

        return ConfirmEmailOutcome.Success;
    }

    public async Task ResendVerificationEmailAsync(string email, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null || user.EmailConfirmed)
        {
            // No account with this email, or it's already verified -
            // nothing to do. The caller (AuthController) was never told
            // which case this was and never will be - see
            // IIdentityService.ResendVerificationEmailAsync's doc comment.
            return;
        }

        // AUTH-10: "requesting a new link invalidates the previous one."
        // Identity's email-confirmation tokens are validated by recomputing
        // a hash from the user's CURRENT security stamp - they are NOT
        // tracked individually, so simply generating a second token does
        // NOT by itself invalidate the first (both would stay valid until
        // their own 30-minute expiry). Explicitly rotating the stamp first
        // is what makes every previously issued token fail validation from
        // this point on.
        await userManager.UpdateSecurityStampAsync(user);

        await SendVerificationEmailAsync(user, cancellationToken);
    }

    public async Task ForgotPasswordAsync(string email, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            // No account with this email - nothing to do, and the caller
            // was never told this was the reason (AUTH-06's anti-enumeration
            // contract, identical in spirit to AUTH-10's resend-verification).
            return;
        }

        try
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(user);
            var encodedToken = WebUtility.UrlEncode(token);
            var link = $"{frontendOptions.Value.BaseUrl}/reset-password?userId={user.Id}&token={encodedToken}";

            await emailSender.SendAsync(
                user.Email!,
                "Reset your WealthBank password",
                Email.EmailTemplate.Build(
                    "Reset your password",
                    """
                    <p style="margin: 0 0 12px;">We received a request to reset your WealthBank password. This link expires in 30 minutes.</p>
                    <p style="margin: 0;">If you didn't request this, you can safely ignore this email - your password hasn't been changed.</p>
                    """,
                    ("Choose a new password", link)),
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send password reset email to {Email}", user.Email);
        }
    }

    public async Task<ResetPasswordOutcome> ResetPasswordAsync(
        Guid userId, string token, string newPassword, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return ResetPasswordOutcome.Failure(["This reset link is invalid or has expired."]);
        }

        var result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
        {
            // Identity's own error descriptions here are safe to surface
            // directly (unlike login's generic failure): reaching this
            // endpoint already requires a token that LOOKS like it came
            // from a real reset email, so a weak-password message doesn't
            // tell an attacker anything about whether the account exists
            // that the URL itself doesn't already imply.
            return ResetPasswordOutcome.Failure(result.Errors.Select(e => e.Description).ToArray());
        }

        // AUTH-06: "a successful reset revokes all of the user's refresh
        // tokens (logs out every device)" - deliberately ALL of this
        // user's tokens across every family/session, not just one (compare
        // LogoutAsync, which only ever touches the single session it's
        // called from, and the reuse-detection path, which only revokes one
        // family). A password reset is the strongest possible signal that
        // every existing session should be treated as no longer trusted.
        await RevokeAllTokensForUserAsync(userId, clock.UtcNow, cancellationToken);

        // §7: "Password changed" - in-app + a security-alert email,
        // distinct from the "reset requested" link email sent above in
        // ForgotPasswordAsync.
        await notificationService.NotifyPasswordChangedAsync(userId, cancellationToken);

        return ResetPasswordOutcome.Success;
    }

    public async Task<LoginOutcome> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return LoginOutcome.Failure;
        }

        var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            return LoginOutcome.Failure;
        }

        // AUTH-09: this is the moment a staff account stops being forced
        // to change its password - the whole point of this method.
        user.MustChangePassword = false;
        await userManager.UpdateAsync(user);

        // Same "every device" posture as ResetPasswordAsync - a password
        // change is a trust boundary either way it happens.
        await RevokeAllTokensForUserAsync(userId, clock.UtcNow, cancellationToken);
        await notificationService.NotifyPasswordChangedAsync(userId, cancellationToken);
        await auditLogger.LogAsync(userId, user.Email, AuditActions.PasswordChanged, null, cancellationToken);

        var roles = await userManager.GetRolesAsync(user);
        var profile = await dbContext.CustomerProfiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        var staffProfile = profile is null
            ? await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            : null;
        var subject = new TokenSubject(
            user.Id, user.Email!, profile?.FullName ?? staffProfile?.FullName ?? user.Email!, roles.ToArray(), MustChangePassword: false);

        var accessToken = jwtTokenGenerator.GenerateAccessToken(subject);
        var (rawRefreshToken, refreshTokenEntity) = IssueRefreshTokenFamily(userId);
        dbContext.RefreshTokens.Add(refreshTokenEntity);
        await dbContext.SaveChangesAsync(cancellationToken);

        var userSummary = new UserSummary(user.Id, user.Email!, subject.DisplayName, roles.ToArray());

        return LoginOutcome.Success(accessToken, rawRefreshToken, refreshTokenEntity.ExpiresAtUtc, userSummary);
    }

    private async Task RevokeAllTokensForUserAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var activeTokens = await dbContext.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(nowUtc, replacedByTokenId: null);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SendVerificationEmailAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        try
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var encodedToken = WebUtility.UrlEncode(token);
            var link = $"{frontendOptions.Value.BaseUrl}/verify-email?userId={user.Id}&token={encodedToken}";

            await emailSender.SendAsync(
                user.Email!,
                "Verify your WealthBank email address",
                Email.EmailTemplate.Build(
                    "Verify your email address",
                    """
                    <p style="margin: 0 0 12px;">Welcome to WealthBank. This link expires in 30 minutes.</p>
                    <p style="margin: 0;">If you didn't create this account, you can ignore this email.</p>
                    """,
                    ("Verify email address", link)),
                cancellationToken);
        }
        catch (Exception ex)
        {
            // See the comment at the RegisterCustomerAsync call site: a
            // failed send is logged, never thrown - it must not fail
            // registration, and for resend, the caller already gets a
            // generic "if that email exists..." response regardless.
            logger.LogError(ex, "Failed to send verification email to {Email}", user.Email);
        }
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var activeTokensInFamily = await dbContext.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokensInFamily)
        {
            token.Revoke(nowUtc, replacedByTokenId: null);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private (string RawToken, RefreshToken Entity) IssueRefreshTokenFamily(Guid userId)
    {
        var rawToken = GenerateRawToken();
        var entity = RefreshToken.IssueNewFamily(userId, Hash(rawToken), clock.UtcNow, RefreshTokenLifetime);
        return (rawToken, entity);
    }

    private TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(jwtOptions.Value.RefreshTokenDays);

    /// <summary>512 bits of randomness, base64-encoded - unguessable, and
    /// distinct from the JWT access token in both format and purpose.</summary>
    private static string GenerateRawToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    /// <summary>
    /// SHA-256 is fine here (unlike passwords, which need a SLOW hash like
    /// PBKDF2/bcrypt to resist brute-forcing a short, human-guessable
    /// secret). A refresh token is already 512 random bits - nothing will
    /// ever brute-force it, so a fast cryptographic hash is correct, not a
    /// shortcut.
    /// </summary>
    private static string Hash(string rawToken)
    {
        var bytes = SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes);
    }
}
