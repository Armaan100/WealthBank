using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using WealthBank.Application.Abstractions;
using WealthBank.Infrastructure.Identity;

namespace WealthBank.Api.IntegrationTests;

/// <summary>Covers KYC-01..08 and FILE-01..05 end-to-end against the real database AND real LocalStack S3.</summary>
public class KycControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public KycControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
    }

    private const string Password = "Str0ng!Pass";

    // A minimal, valid 1-page PDF - real magic bytes, not just a renamed
    // text file, so FILE-01's signature check genuinely has something
    // correct to accept.
    private static readonly byte[] ValidPdfBytes = "%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF"u8.ToArray();

    // Shaped like a real PAN (5 letters, 4 digits, 1 letter) since the
    // profile validator now enforces that exact format.
    private static string RandomPan()
    {
        var hex = Guid.NewGuid().ToString("N");
        char Letter(int i) => (char)('A' + Convert.ToInt32(hex[i].ToString(), 16));
        char Digit(int i) => (char)('0' + Convert.ToInt32(hex[i].ToString(), 16) % 10);
        return $"{Letter(0)}{Letter(1)}{Letter(2)}{Letter(3)}{Letter(4)}{Digit(5)}{Digit(6)}{Digit(7)}{Digit(8)}{Letter(9)}";
    }

    private async Task<(HttpClient Client, Guid UserId)> RegisterAndAuthenticateAsync()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Kyc Test User",
            email,
            mobileNumber = "9876500000",
            password = Password,
            acceptedTerms = true,
        });

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);

        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var userId = Guid.Parse(me.GetProperty("id").GetString()!);
        return (client, userId);
    }

    // Officers are created by Admin (AUTH-09, not built yet) - there's no
    // HTTP path to become one, so the test seeds one directly through
    // UserManager, the same way RoleSeeder seeds roles at app start-up.
    private async Task<HttpClient> RegisterOfficerAndAuthenticateAsync()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { Email = email, UserName = email, EmailConfirmed = true };
            await userManager.CreateAsync(user, Password);
            await userManager.AddToRoleAsync(user, RoleNames.Officer);
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private static object CompleteProfilePayload() => new
    {
        fullName = "Kyc Test User",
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
        govId = RandomPan(),
    };

    private static HttpContent BuildUploadBody(byte[] bytes, string contentType = "application/pdf")
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", "document.pdf");
        return form;
    }

    [Fact]
    public async Task GetMyStatus_ForNewCustomer_IsNotStarted()
    {
        var (client, _) = await RegisterAndAuthenticateAsync();

        var response = await client.GetAsync("/api/kyc/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var status = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("NotStarted", status.GetProperty("overallStatus").GetString());
    }

    [Fact]
    public async Task UploadDocument_BeforeProfileIsComplete_IsRejected()
    {
        var (client, _) = await RegisterAndAuthenticateAsync();

        var response = await client.PostAsync("/api/kyc/documents/IdProof", BuildUploadBody(ValidPdfBytes));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UploadDocument_WithFileThatIsNotReallyAPdfOrImage_IsRejectedOnMagicBytes()
    {
        var (client, _) = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());

        // Claims to be a PDF (content-type), but the actual bytes are plain
        // text - FILE-01 checks the signature, not the declared type.
        var response = await client.PostAsync(
            "/api/kyc/documents/IdProof", BuildUploadBody("not a real pdf"u8.ToArray()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UploadDocument_ExceedingFiveMegabytes_IsRejected()
    {
        var (client, _) = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());

        var oversized = new byte[5 * 1024 * 1024 + 1024];
        "%PDF-1.4"u8.ToArray().CopyTo(oversized, 0);

        var response = await client.PostAsync("/api/kyc/documents/IdProof", BuildUploadBody(oversized));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task FullLifecycle_UploadAllFour_ThenOfficerVerifiesAll_OverallBecomesVerified()
    {
        var (client, userId) = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());

        Guid?[] documentIds = new Guid?[4];
        string[] types = ["IdProof", "AddressProof", "Photo", "PanCard"];
        for (var i = 0; i < types.Length; i++)
        {
            var upload = await client.PostAsync($"/api/kyc/documents/{types[i]}", BuildUploadBody(ValidPdfBytes));
            Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
            var body = await upload.Content.ReadFromJsonAsync<JsonElement>();
            documentIds[i] = Guid.Parse(body.GetProperty("documentId").GetString()!);
        }

        var statusAfterUpload = await (await client.GetAsync("/api/kyc/status")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Submitted", statusAfterUpload.GetProperty("overallStatus").GetString());

        var officer = await RegisterOfficerAndAuthenticateAsync();

        var queue = await (await officer.GetAsync("/api/kyc/queue")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(
            queue.EnumerateArray(), e => Guid.Parse(e.GetProperty("customerUserId").GetString()!) == userId);

        foreach (var documentId in documentIds)
        {
            var verify = await officer.PostAsync($"/api/kyc/documents/{documentId}/verify", content: null);
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        var finalStatus = await (await client.GetAsync("/api/kyc/status")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Verified", finalStatus.GetProperty("overallStatus").GetString());
    }

    [Fact]
    public async Task OfficerRejectsDocument_CustomerSeesNeutralMessage_NotTheRawReasonCode()
    {
        var (client, userId) = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());
        var upload = await client.PostAsync("/api/kyc/documents/IdProof", BuildUploadBody(ValidPdfBytes));
        var documentId = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("documentId").GetString();

        var officer = await RegisterOfficerAndAuthenticateAsync();
        var reject = await officer.PostAsJsonAsync(
            $"/api/kyc/documents/{documentId}/reject",
            new { reasonCode = "SuspectedTampering", comment = "edges look cut" });
        Assert.Equal(HttpStatusCode.NoContent, reject.StatusCode);

        var customerView = await (await client.GetAsync("/api/kyc/status")).Content.ReadFromJsonAsync<JsonElement>();
        var idProofDoc = customerView.GetProperty("documents").EnumerateArray()
            .Single(d => d.GetProperty("documentType").GetString() == "IdProof");

        Assert.Equal("Rejected", idProofDoc.GetProperty("status").GetString());
        Assert.DoesNotContain("tampering", idProofDoc.GetProperty("rejectionReason").GetString(), StringComparison.OrdinalIgnoreCase);
        // The customer-facing JSON shape has no raw-code field at all for this endpoint.
        Assert.False(idProofDoc.TryGetProperty("rejectionReasonCode", out _));

        var officerView = await (await officer.GetAsync($"/api/kyc/customers/{userId}/status"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var officerIdProofDoc = officerView.GetProperty("documents").EnumerateArray()
            .Single(d => d.GetProperty("documentType").GetString() == "IdProof");
        Assert.Equal("SuspectedTampering", officerIdProofDoc.GetProperty("rejectionReasonCode").GetString());
    }

    [Fact]
    public async Task BR14_OfficerCannotVerifyTheirOwnAccountsDocument()
    {
        // Identity's unique-email constraint (and AdminService refusing to
        // create staff for an email that already has an account) means the
        // only way a single person ends up as both customer and officer is
        // the SAME Identity user id holding both - simulated here by adding
        // the Officer role directly to an already-registered customer.
        var (client, userId) = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());
        var upload = await client.PostAsync("/api/kyc/documents/IdProof", BuildUploadBody(ValidPdfBytes));
        var documentId = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("documentId").GetString();

        var email = (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("email").GetString();
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByIdAsync(userId.ToString());
            await userManager.AddToRoleAsync(user!, RoleNames.Officer);
        }

        // The role claim is baked into the JWT at login, so a fresh login is
        // needed to pick up the just-added Officer role.
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);

        var verify = await client.PostAsync($"/api/kyc/documents/{documentId}/verify", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, verify.StatusCode);
    }

    [Fact]
    public async Task DownloadUrl_ForAnotherCustomersDocument_ReturnsNotFound()
    {
        var (owner, _) = await RegisterAndAuthenticateAsync();
        await owner.PutAsJsonAsync("/api/profile", CompleteProfilePayload());
        var upload = await owner.PostAsync("/api/kyc/documents/IdProof", BuildUploadBody(ValidPdfBytes));
        var documentId = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("documentId").GetString();

        var ownOwnUrl = await owner.GetAsync($"/api/kyc/documents/{documentId}/download-url");
        Assert.Equal(HttpStatusCode.OK, ownOwnUrl.StatusCode);

        var (stranger, _) = await RegisterAndAuthenticateAsync();
        var strangerAttempt = await stranger.GetAsync($"/api/kyc/documents/{documentId}/download-url");
        Assert.Equal(HttpStatusCode.NotFound, strangerAttempt.StatusCode);
    }

    [Fact]
    public async Task Queue_ForNonOfficerCustomer_IsForbidden()
    {
        var (client, _) = await RegisterAndAuthenticateAsync();
        var response = await client.GetAsync("/api/kyc/queue");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private sealed record LoginResponse(string AccessToken);
}
