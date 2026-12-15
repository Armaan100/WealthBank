using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WealthBank.Api.IntegrationTests;

/// <summary>
/// Covers AUTH-01/AUTH-02 (register) end-to-end, against the real app and
/// the real local Postgres database (the one docker-compose starts) - not
/// mocks. Each test uses a fresh, random email so tests don't collide with
/// each other or with data left by manual testing.
///
/// Known limitation, worth fixing before this test file grows much further:
/// this writes real rows into the SAME database you use for local manual
/// testing (whatever ConnectionStrings:Database points to in
/// appsettings.Development.json). That's fine for a handful of tests today;
/// once there are many, or once CI needs to run this suite, the standard
/// fix is Testcontainers.PostgreSql - spin up a throwaway Postgres
/// container per test run instead of touching a shared one.
/// </summary>
public class AuthControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public AuthControllerTests(WebApplicationFactory<Program> factory)
    {
        _client = factory
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();
    }

    private static object ValidRegisterPayload(string email) => new
    {
        fullName = "Test Customer",
        email,
        mobileNumber = "9876543210",
        password = "Str0ng!Pass",
        acceptedTerms = true,
    };

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@example.com";

    [Fact]
    public async Task Register_WithValidData_ReturnsCreated()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/register", ValidRegisterPayload(UniqueEmail()));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Register_WithWeakPassword_ReturnsValidationProblem()
    {
        var payload = new
        {
            fullName = "Test Customer",
            email = UniqueEmail(),
            mobileNumber = "9876543210",
            password = "weak", // fails AUTH-02 on every rule at once
            acceptedTerms = true,
        };

        var response = await _client.PostAsJsonAsync("/api/auth/register", payload);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_WithDuplicateEmail_ReturnsBadRequest()
    {
        var email = UniqueEmail();

        var first = await _client.PostAsJsonAsync("/api/auth/register", ValidRegisterPayload(email));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var second = await _client.PostAsJsonAsync("/api/auth/register", ValidRegisterPayload(email));
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task Register_WithoutAcceptingTerms_ReturnsValidationProblem()
    {
        var payload = new
        {
            fullName = "Test Customer",
            email = UniqueEmail(),
            mobileNumber = "9876543210",
            password = "Str0ng!Pass",
            acceptedTerms = false, // AUTH-01: consent is mandatory
        };

        var response = await _client.PostAsJsonAsync("/api/auth/register", payload);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
