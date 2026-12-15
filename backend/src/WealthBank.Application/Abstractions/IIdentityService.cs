namespace WealthBank.Application.Abstractions;

/// <summary>
/// Everything about creating/checking an account that genuinely requires
/// ASP.NET Identity (password hashing, lockout tracking, role assignment -
/// all Infrastructure-layer, framework-specific concerns). The Application
/// layer and the API controller only ever see THIS interface, never
/// UserManager/SignInManager directly - that's what keeps Identity
/// swappable and keeps Application testable without a real database.
/// </summary>
public interface IIdentityService
{
    Task<RegisterOutcome> RegisterCustomerAsync(
        string email,
        string password,
        string fullName,
        string mobileNumber,
        CancellationToken cancellationToken);

    /// <summary>AUTH-04/AUTH-05: issues an access token + starts a new refresh token family.</summary>
    Task<LoginOutcome> LoginAsync(string email, string password, CancellationToken cancellationToken);

    /// <summary>AUTH-04: rotates a refresh token - validates, revokes it, issues the next one in its family.</summary>
    Task<RefreshOutcome> RefreshAsync(string rawRefreshToken, CancellationToken cancellationToken);

    /// <summary>AUTH-07: revokes a single refresh token (does not touch the rest of its family).</summary>
    Task LogoutAsync(string rawRefreshToken, CancellationToken cancellationToken);

    /// <summary>
    /// AUTH-03: confirms the email using the token from the link the
    /// customer clicked. The link's query string is `?userId=...&amp;token=...`
    /// (the standard ASP.NET Identity confirm-email shape), so this takes
    /// userId directly rather than looking it up by email.
    /// </summary>
    Task<ConfirmEmailOutcome> ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken);

    /// <summary>
    /// AUTH-10: invalidates any previously-issued verification link for this
    /// email (if one exists) and sends a fresh one. Deliberately returns
    /// nothing meaningful - see AuthController.ResendVerification for why:
    /// the response to the CALLER must be identical whether the email
    /// exists, is already verified, or doesn't exist at all.
    /// </summary>
    Task ResendVerificationEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// AUTH-06: sends a password reset link if (and only if, internally)
    /// the email has an account. Same anti-enumeration contract as
    /// ResendVerificationEmailAsync - returns nothing, so the caller can't
    /// leak what actually happened.
    /// </summary>
    Task ForgotPasswordAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// AUTH-06: sets the new password and, on success, revokes EVERY
    /// refresh token the user has across ALL devices/sessions ("logs out
    /// every device") - not just one family, unlike logout (AUTH-07) which
    /// only ever touches the one session it was called from.
    /// </summary>
    Task<ResetPasswordOutcome> ResetPasswordAsync(
        Guid userId, string token, string newPassword, CancellationToken cancellationToken);

    /// <summary>
    /// AUTH-09's "must change password on first login" (also usable by any
    /// logged-in user who just wants to change their password). Requires
    /// the CURRENT password - unlike ResetPasswordAsync, there's no emailed
    /// token proving account ownership here, so the current password is
    /// what proves it instead. Issues a fresh token pair so the caller
    /// doesn't need a second round trip just to drop the must-change flag.
    /// </summary>
    Task<LoginOutcome> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken);
}

/// <summary>
/// The result of a register attempt. Deliberately NOT an exception: a
/// duplicate email or a policy-rejected password are expected, everyday
/// outcomes of this operation, not a system failure - exceptions are
/// reserved for the unexpected (see GlobalExceptionHandler). The caller
/// (the controller) decides how to turn this into an HTTP response.
/// </summary>
public sealed record RegisterOutcome(bool Succeeded, Guid? UserId, IReadOnlyList<string> Errors)
{
    public static RegisterOutcome Success(Guid userId) => new(true, userId, []);

    public static RegisterOutcome Failure(IReadOnlyList<string> errors) => new(false, null, errors);
}

/// <summary>
/// AUTH-05: deliberately has only ONE failure shape, no matter the real
/// reason (no such email, wrong password, or account locked out). That's
/// what "login error messages never reveal whether the email exists"
/// actually means in code - the controller can't leak a distinction the
/// Application layer never gives it.
/// </summary>
public sealed record LoginOutcome(
    bool Succeeded,
    AccessToken? AccessToken,
    string? RawRefreshToken,
    DateTime? RefreshTokenExpiresAtUtc,
    UserSummary? User)
{
    public static LoginOutcome Success(
        AccessToken accessToken, string rawRefreshToken, DateTime refreshExpiresAtUtc, UserSummary user) =>
        new(true, accessToken, rawRefreshToken, refreshExpiresAtUtc, user);

    public static readonly LoginOutcome Failure = new(false, null, null, null, null);
}

public sealed record UserSummary(Guid Id, string Email, string DisplayName, IReadOnlyList<string> Roles, bool MustChangePassword = false);

public sealed record RefreshOutcome(
    bool Succeeded,
    AccessToken? AccessToken,
    string? RawRefreshToken,
    DateTime? RefreshTokenExpiresAtUtc)
{
    public static RefreshOutcome Success(AccessToken accessToken, string rawRefreshToken, DateTime refreshExpiresAtUtc) =>
        new(true, accessToken, rawRefreshToken, refreshExpiresAtUtc);

    public static readonly RefreshOutcome Failure = new(false, null, null, null);
}

public sealed record ConfirmEmailOutcome(bool Succeeded, string? Error)
{
    public static readonly ConfirmEmailOutcome Success = new(true, null);

    public static ConfirmEmailOutcome Failure(string error) => new(false, error);
}

public sealed record ResetPasswordOutcome(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static readonly ResetPasswordOutcome Success = new(true, []);

    public static ResetPasswordOutcome Failure(IReadOnlyList<string> errors) => new(false, errors);
}
