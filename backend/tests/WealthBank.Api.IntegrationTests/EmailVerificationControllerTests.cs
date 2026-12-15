using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WealthBank.Api.IntegrationTests;

/// <summary>
/// Covers AUTH-03/AUTH-10's request-handling behaviour that DOESN'T require
/// reading the real token out of a sent email. The full round-trip (resend
/// -> read Mailpit -> confirm with the real token -> confirm an old token
/// now fails) was verified manually against the real local Mailpit
/// instance - it isn't automated here because CI has no mail server to
/// read from (docker-compose's Mailpit only exists on a developer machine).
/// </summary>
public class EmailVerificationControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public EmailVerificationControllerTests(WebApplicationFactory<Program> factory)
    {
        _client = factory
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();
    }

    [Fact]
    public async Task ResendVerification_ForUnknownEmail_StillReturns202()
    {
        // AUTH-10's anti-enumeration guarantee: an email with no account at
        // all must get the exact same response as one that does.
        var response = await _client.PostAsJsonAsync(
            "/api/auth/resend-verification", new { email = $"{Guid.NewGuid():N}@example.com" });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task ResendVerification_WithInvalidEmailFormat_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/resend-verification", new { email = "not-an-email" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ConfirmEmail_WithGarbageToken_ReturnsBadRequest()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/confirm-email", new { userId = Guid.NewGuid(), token = "not-a-real-token" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ConfirmEmail_WithMissingFields_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/confirm-email", new { userId = Guid.Empty, token = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
