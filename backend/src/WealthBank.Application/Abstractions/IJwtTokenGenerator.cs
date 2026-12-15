namespace WealthBank.Application.Abstractions;

/// <summary>
/// The claims that go into an access token - a lightweight, Infrastructure-free
/// description of "who this is", passed in by whatever already looked the
/// user up (IdentityService). Application never touches ApplicationUser or
/// UserManager directly, only this plain DTO.
/// </summary>
public sealed record TokenSubject(Guid UserId, string Email, string DisplayName, IReadOnlyList<string> Roles, bool MustChangePassword = false);

public sealed record AccessToken(string Value, DateTime ExpiresAtUtc);

/// <summary>
/// Turns a TokenSubject into a signed JWT. Implemented in Infrastructure
/// (it needs the signing key, an Infrastructure/config concern) - this
/// interface is what lets Application ask for a token without knowing HOW
/// one is produced or what algorithm/library does it.
/// </summary>
public interface IJwtTokenGenerator
{
    AccessToken GenerateAccessToken(TokenSubject subject);
}
