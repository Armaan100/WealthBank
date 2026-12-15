using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.Identity;

public sealed class JwtTokenGenerator(IOptions<JwtOptions> options) : IJwtTokenGenerator
{
    public AccessToken GenerateAccessToken(TokenSubject subject)
    {
        var jwt = options.Value;
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(jwt.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, subject.UserId.ToString()),
            new(JwtRegisteredClaimNames.Email, subject.Email),
            new("name", subject.DisplayName),
            // AUTH-09: read by MustChangePasswordMiddleware on every request -
            // in the token itself so enforcement needs no extra DB lookup per request.
            new("must_change_password", subject.MustChangePassword ? "true" : "false"),
            // A unique id per token (not per family) - lets a future audit
            // log tie a specific API call back to the exact token used.
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };

        // One claim per role, using the standard ClaimTypes.Role claim type
        // so [Authorize(Roles = "Officer")] on later endpoints works with no
        // extra configuration - ASP.NET's role-based authorization reads
        // exactly this claim type.
        claims.AddRange(subject.Roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: jwt.Issuer,
            audience: jwt.Audience,
            claims: claims,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        var value = new JwtSecurityTokenHandler().WriteToken(token);

        return new AccessToken(value, expiresAtUtc);
    }
}
