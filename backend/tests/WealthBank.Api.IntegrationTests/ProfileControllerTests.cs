using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WealthBank.Api.IntegrationTests;

/// <summary>Covers PROF-01..06 and PROF-08 end-to-end against the real database.</summary>
public class ProfileControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ProfileControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
    }

    private const string Password = "Str0ng!Pass";

    private async Task<HttpClient> RegisterAndAuthenticateAsync(string? mobileNumber = null)
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Profile Test User",
            email,
            mobileNumber = mobileNumber ?? "9876500000",
            password = Password,
            acceptedTerms = true,
        });

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    // A fresh value per call (not a fixed literal) - the dev database this
    // runs against is persistent across test runs (unlike the in-memory
    // WebApplicationFactory host itself), so a hard-coded gov ID would
    // collide with a row a PREVIOUS run already committed and PROF-08
    // would correctly - but misleadingly - reject it as a real duplicate.
    // Shaped like a real PAN (5 letters, 4 digits, 1 letter) since the
    // validator now enforces that exact format.
    private static string UniqueGovId()
    {
        var hex = Guid.NewGuid().ToString("N");
        char Letter(int i) => (char)('A' + Convert.ToInt32(hex[i].ToString(), 16));
        char Digit(int i) => (char)('0' + Convert.ToInt32(hex[i].ToString(), 16) % 10);
        return $"{Letter(0)}{Letter(1)}{Letter(2)}{Letter(3)}{Letter(4)}{Digit(5)}{Digit(6)}{Digit(7)}{Digit(8)}{Letter(9)}";
    }

    private static object ValidProfilePayload(string? govId = null) => new
    {
        fullName = "Jane Doe",
        mobileNumber = "9876500000",
        dateOfBirth = "1990-05-15",
        gender = "Female",
        nationality = "Indian",
        currentAddress = new { street = "1 MG Road", city = "Pune", state = "MH", postalCode = "411001", country = "India" },
        permanentAddress = (object?)null,
        addressSameAsCurrent = true,
        employmentType = "Salaried",
        employerName = "Acme Corp",
        annualIncome = 1200000,
        govId = govId ?? UniqueGovId(),
    };

    [Fact]
    public async Task Get_WithoutToken_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_ForNewlyRegisteredUser_IsZeroPercentCompleteWithNoGovId()
    {
        var client = await RegisterAndAuthenticateAsync();

        var response = await client.GetAsync("/api/profile");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var profile = await response.Content.ReadFromJsonAsync<ProfileResponse>();
        Assert.Equal(0, profile!.CompletionPercentage);
        Assert.False(profile.IsComplete);
        Assert.Null(profile.GovId);
    }

    [Fact]
    public async Task Update_WithFullValidProfile_Returns100PercentCompleteAndMirrorsPermanentAddress()
    {
        var client = await RegisterAndAuthenticateAsync();
        var govId = UniqueGovId();

        var response = await client.PutAsJsonAsync("/api/profile", ValidProfilePayload(govId: govId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var profile = await response.Content.ReadFromJsonAsync<ProfileResponse>();
        Assert.Equal(100, profile!.CompletionPercentage);
        Assert.True(profile.IsComplete);
        Assert.Equal(govId, profile.GovId); // decrypted back, visible to the owner
        Assert.NotNull(profile.PermanentAddress);
        Assert.Equal(profile.CurrentAddress!.City, profile.PermanentAddress!.City); // PROF-02: sameAsCurrent mirrors it
    }

    [Fact]
    public async Task Update_WithCustomerUnder18_ReturnsValidationProblem()
    {
        var client = await RegisterAndAuthenticateAsync();

        var payload = ValidProfilePayload();
        var json = System.Text.Json.JsonSerializer.SerializeToNode(payload)!.AsObject();
        json["dateOfBirth"] = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-10).ToString("yyyy-MM-dd");

        var response = await client.PutAsJsonAsync("/api/profile", json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithSalariedEmploymentAndNoEmployerName_ReturnsValidationProblem()
    {
        var client = await RegisterAndAuthenticateAsync();

        var payload = ValidProfilePayload();
        var json = System.Text.Json.JsonSerializer.SerializeToNode(payload)!.AsObject();
        json["employerName"] = null;

        var response = await client.PutAsJsonAsync("/api/profile", json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithGovIdAlreadyRegisteredToAnotherCustomer_IsRejected()
    {
        var sharedGovId = UniqueGovId();
        var firstCustomer = await RegisterAndAuthenticateAsync(mobileNumber: "9000000001");
        var firstSave = await firstCustomer.PutAsJsonAsync("/api/profile", ValidProfilePayload(govId: sharedGovId));
        Assert.Equal(HttpStatusCode.OK, firstSave.StatusCode);

        var secondCustomer = await RegisterAndAuthenticateAsync(mobileNumber: "9000000002");
        // Same gov ID, different letter case - PROF-08's uniqueness check
        // normalizes case, so this must still collide.
        var secondSave = await secondCustomer.PutAsJsonAsync("/api/profile", ValidProfilePayload(govId: sharedGovId.ToLowerInvariant()));

        Assert.Equal(HttpStatusCode.BadRequest, secondSave.StatusCode);
    }

    [Fact]
    public async Task Update_ResubmittingOwnUnchangedGovId_Succeeds()
    {
        var client = await RegisterAndAuthenticateAsync();
        var govId = UniqueGovId();
        await client.PutAsJsonAsync("/api/profile", ValidProfilePayload(govId: govId));

        var secondSave = await client.PutAsJsonAsync("/api/profile", ValidProfilePayload(govId: govId));
        Assert.Equal(HttpStatusCode.OK, secondSave.StatusCode);
    }

    [Fact]
    public async Task OnboardingStatus_ForUnverifiedNewUser_CurrentStepIsVerifyEmail()
    {
        var client = await RegisterAndAuthenticateAsync();

        var response = await client.GetAsync("/api/profile/onboarding-status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var status = await response.Content.ReadFromJsonAsync<OnboardingStatusResponse>();
        var currentStep = status!.Steps.Single(s => s.IsCurrent);
        Assert.Equal("verify-email", currentStep.Key);
        Assert.False(status.Steps.Single(s => s.Key == "submit-kyc").Completed);
    }

    private sealed record LoginResponse(string AccessToken);

    private sealed record AddressResponse(string Street, string City, string State, string PostalCode, string Country);

    private sealed record ProfileResponse(
        int CompletionPercentage, bool IsComplete, string? GovId, AddressResponse? CurrentAddress, AddressResponse? PermanentAddress);

    private sealed record OnboardingStepResponse(string Key, bool Completed, bool IsCurrent);

    private sealed record OnboardingStatusResponse(List<OnboardingStepResponse> Steps);
}
