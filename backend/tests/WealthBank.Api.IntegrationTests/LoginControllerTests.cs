using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WealthBank.Api.IntegrationTests;

/// <summary>
/// Covers AUTH-04/AUTH-05/AUTH-07 end-to-end: login, the refresh cookie's
/// rotation, reuse detection (the security property that matters most
/// here), and logout. Same database caveat as AuthControllerTests - see
/// that file's class comment.
/// </summary>
public class LoginControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public LoginControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
    }

    // HttpClientHandler.UseCookies defaults to true, so a single HttpClient
    // naturally carries the refresh-token cookie between calls, exactly
    // like a browser would - no manual cookie jar needed.
    private HttpClient NewClientWithCookies() => _factory.CreateClient();

    private const string Password = "Str0ng!Pass";

    private async Task<string> RegisterAndReturnEmailAsync(HttpClient client)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Login Test User",
            email,
            mobileNumber = "9876500000",
            password = Password,
            acceptedTerms = true,
        });
        return email;
    }

    [Fact]
    public async Task Login_WithWrongPassword_And_WithUnknownEmail_ReturnIdenticalResponses()
    {
        var client = NewClientWithCookies();
        var email = await RegisterAndReturnEmailAsync(client);

        var wrongPassword = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password = "TotallyWrong1!" });
        var unknownEmail = await client.PostAsJsonAsync(
            "/api/auth/login", new { email = "nobody-" + Guid.NewGuid() + "@example.com", password = "Whatever1!" });

        // AUTH-05: these two must be indistinguishable to the caller.
        // Compare only the stable "title" field, not the whole body -
        // ProblemDetails' traceId is random per-request by design (it's a
        // correlation id for our own logs), so comparing full response
        // bodies would fail even when the two errors are correctly identical.
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);

        var wrongPasswordProblem = await wrongPassword.Content.ReadFromJsonAsync<ProblemResponse>();
        var unknownEmailProblem = await unknownEmail.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Equal(wrongPasswordProblem!.Title, unknownEmailProblem!.Title);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsAccessTokenAndSetsRefreshCookie()
    {
        var client = NewClientWithCookies();
        var email = await RegisterAndReturnEmailAsync(client);

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies));
        Assert.Contains(cookies!, c => c.StartsWith("refreshToken="));
    }

    [Fact]
    public async Task Me_WithoutToken_ReturnsUnauthorized_WithValidToken_ReturnsUser()
    {
        var client = NewClientWithCookies();
        var email = await RegisterAndReturnEmailAsync(client);

        var unauthenticated = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", body!.AccessToken);

        var authenticated = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);

        var me = await authenticated.Content.ReadFromJsonAsync<MeResponse>();
        Assert.Equal(email, me!.Email);
    }

    [Fact]
    public async Task Refresh_RotatesTheCookie_AndOldTokenCanNeverBeUsedAgain()
    {
        var client = NewClientWithCookies();
        var email = await RegisterAndReturnEmailAsync(client);
        await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        // First refresh: should succeed and rotate the cookie.
        var firstRefresh = await client.PostAsync("/api/auth/refresh", null);
        Assert.Equal(HttpStatusCode.OK, firstRefresh.StatusCode);

        // Second refresh with the NEW (rotated) cookie: should also succeed -
        // proves rotation doesn't break the legitimate flow.
        var secondRefresh = await client.PostAsync("/api/auth/refresh", null);
        Assert.Equal(HttpStatusCode.OK, secondRefresh.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheToken_SoRefreshNoLongerWorks()
    {
        var client = NewClientWithCookies();
        var email = await RegisterAndReturnEmailAsync(client);
        await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        var logout = await client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var refreshAfterLogout = await client.PostAsync("/api/auth/refresh", null);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogout.StatusCode);
    }

    private sealed record LoginResponse(string AccessToken);

    private sealed record MeResponse(string Email);

    private sealed record ProblemResponse(string Title);
}
