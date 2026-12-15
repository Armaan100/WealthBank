using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WealthBank.Api.IntegrationTests;

/// <summary>
/// Covers AUTH-06's request-handling behaviour that doesn't require reading
/// the real token out of a sent email. The full round-trip - forgot-password
/// -> read Mailpit -> reset with the real token -> confirm every device's
/// refresh token was revoked -> confirm the old token can't be replayed -
/// was verified manually against the real local Mailpit instance (see the
/// session notes); it isn't automated here for the same reason as
/// EmailVerificationControllerTests: CI has no mail server to read from.
/// </summary>
public class PasswordResetControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public PasswordResetControllerTests(WebApplicationFactory<Program> factory)
    {
        _client = factory
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();
    }

    [Fact]
    public async Task ForgotPassword_ForUnknownEmail_StillReturns202()
    {
        // AUTH-06's anti-enumeration guarantee, same principle as AUTH-10.
        var response = await _client.PostAsJsonAsync(
            "/api/auth/forgot-password", new { email = $"{Guid.NewGuid():N}@example.com" });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_WithInvalidEmailFormat_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/forgot-password", new { email = "not-an-email" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ResetPassword_WithGarbageToken_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new { userId = Guid.NewGuid(), token = "not-a-real-token", newPassword = "Str0ng!Pass" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ResetPassword_WithWeakNewPassword_ReturnsValidationProblem()
    {
        // AUTH-02's policy applies here too (see PasswordRules.cs) - caught
        // before the token is even checked, same as register.
        var response = await _client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new { userId = Guid.NewGuid(), token = "irrelevant", newPassword = "weak" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
