namespace WealthBank.Domain.Entities;

/// <summary>
/// One link in a chain of rotating refresh tokens (AUTH-04). Every login
/// starts a new "family" (<see cref="FamilyId"/>); every /auth/refresh call
/// revokes the current token and issues the next one in the SAME family.
///
/// Why rotation + a family id, not just one long-lived token: if a refresh
/// token is ever stolen (e.g. leaked logs, XSS), the thief and the real
/// user will eventually both try to use the same already-rotated-away
/// token. Whoever uses it SECOND is presenting a revoked token - that's the
/// signal. At that point we can't tell which of the two is the attacker, so
/// the safe move is to revoke the WHOLE family, forcing a fresh login from
/// everyone. See IIdentityService.RefreshAsync for where that check happens.
///
/// The raw token value itself is never stored - only <see cref="TokenHash"/>
/// (SHA-256) - for the same reason passwords are hashed, not stored plain:
/// a database leak shouldn't hand out usable tokens.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid FamilyId { get; private set; }
    public string TokenHash { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }

    private RefreshToken()
    {
        TokenHash = string.Empty;
    }

    private RefreshToken(
        Guid id,
        Guid userId,
        Guid familyId,
        string tokenHash,
        DateTime createdAtUtc,
        DateTime expiresAtUtc)
    {
        Id = id;
        UserId = userId;
        FamilyId = familyId;
        TokenHash = tokenHash;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
    }

    /// <summary>Starts a brand new token family - called only at login.</summary>
    public static RefreshToken IssueNewFamily(
        Guid userId, string tokenHash, DateTime nowUtc, TimeSpan lifetime)
    {
        return new RefreshToken(
            Guid.NewGuid(), userId, familyId: Guid.NewGuid(), tokenHash, nowUtc, nowUtc + lifetime);
    }

    /// <summary>Continues an existing family - called by /auth/refresh after rotation.</summary>
    public static RefreshToken IssueNextInFamily(
        Guid userId, Guid familyId, string tokenHash, DateTime nowUtc, TimeSpan lifetime)
    {
        return new RefreshToken(
            Guid.NewGuid(), userId, familyId, tokenHash, nowUtc, nowUtc + lifetime);
    }

    public bool IsActive(DateTime nowUtc) => RevokedAtUtc is null && ExpiresAtUtc > nowUtc;

    /// <summary>Called on rotation (pass the new token's id) or on logout (pass null).</summary>
    public void Revoke(DateTime nowUtc, Guid? replacedByTokenId)
    {
        RevokedAtUtc = nowUtc;
        ReplacedByTokenId = replacedByTokenId;
    }
}
