using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using WealthBank.Infrastructure.Identity;

namespace WealthBank.Api.IntegrationTests;

/// <summary>Covers APP-01..09 and DOC-01..03 end-to-end against the real database AND real LocalStack S3.</summary>
public class ApplicationsControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ApplicationsControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
    }

    private const string Password = "Str0ng!Pass";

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

    private async Task<HttpClient> RegisterAndAuthenticateAsync()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Applications Test User",
            email,
            mobileNumber = "9876500000",
            password = Password,
            acceptedTerms = true,
        });

        // BR-04 requires a verified email to submit an application - confirmed
        // directly via UserManager rather than reading the real token out of
        // Mailpit, same reasoning as EmailVerificationControllerTests: CI has
        // no mail server to read from.
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            user!.EmailConfirmed = true;
            await userManager.UpdateAsync(user);
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    // Eligible for every seed product: age ~36 (within every product's
    // range), Salaried with an annual income comfortably above every
    // product's minimum.
    private static object CompleteProfilePayload() => new
    {
        fullName = "Applications Test User",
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

    private async Task CompleteProfileAndKycAsync(HttpClient client)
    {
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());
        foreach (var type in new[] { "IdProof", "AddressProof", "Photo", "PanCard" })
        {
            var upload = await client.PostAsync($"/api/kyc/documents/{type}", BuildUploadBody(ValidPdfBytes));
            Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        }
    }

    private static async Task<Guid> StartDraftAsync(HttpClient client, string productCode)
    {
        var start = await client.PostAsJsonAsync("/api/applications/start", new { productCode });
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var body = await start.Content.ReadFromJsonAsync<JsonElement>();
        return Guid.Parse(body.GetProperty("id").GetString()!);
    }

    [Fact]
    public async Task Catalog_IsPublic_NoAuthenticationNeeded()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/products");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var products = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(products.EnumerateArray(), p => p.GetProperty("code").GetString() == "SAV");
    }

    [Fact]
    public async Task ProductDetail_ForCreditCard_ListsIncomeProofAndFields()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/api/products/CC");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var product = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(
            product.GetProperty("requiredProductDocuments").EnumerateArray(), d => d.GetString() == "IncomeProof");
        Assert.Contains(
            product.GetProperty("fields").EnumerateArray(), f => f.GetProperty("key").GetString() == "requestedLimit");
    }

    [Fact]
    public async Task Eligibility_WithIncomeBelowThreshold_IsNotEligible()
    {
        var client = await RegisterAndAuthenticateAsync();

        // Below CC's 300,000 minimum annual income.
        await client.PutAsJsonAsync("/api/profile", new
        {
            fullName = "Applications Test User",
            mobileNumber = "9876500000",
            dateOfBirth = "1990-05-15",
            gender = "Female",
            nationality = "Indian",
            currentAddress = new { street = "1 MG Road", city = "Pune", state = "MH", postalCode = "411001", country = "India" },
            permanentAddress = (object?)null,
            addressSameAsCurrent = true,
            employmentType = "Salaried",
            employerName = "Acme Corp",
            annualIncome = 100000,
            govId = RandomPan(),
        });

        var response = await client.GetAsync("/api/products/CC/eligibility");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(result.GetProperty("eligible").GetBoolean());
        Assert.NotEmpty(result.GetProperty("reasons").EnumerateArray());
    }

    [Fact]
    public async Task Submit_WithoutKyc_IsRejected()
    {
        var client = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());

        var applicationId = await StartDraftAsync(client, "SAV");
        await client.PutAsJsonAsync($"/api/applications/{applicationId}/draft", new { fields = new { initialDepositAmount = "5000" } });

        var submit = await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);
        Assert.Equal(HttpStatusCode.BadRequest, submit.StatusCode);
    }

    [Fact]
    public async Task SavingsAccount_FullDraftToSubmit_AssignsReferenceNumberAndStatusSubmitted()
    {
        var client = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "SAV");
        var saveDraft = await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/draft", new { fields = new { initialDepositAmount = "5000" } });
        Assert.Equal(HttpStatusCode.NoContent, saveDraft.StatusCode);

        var submit = await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);
        Assert.Equal(HttpStatusCode.NoContent, submit.StatusCode);

        var detail = await (await client.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Submitted", detail.GetProperty("status").GetString());
        Assert.StartsWith("APP-", detail.GetProperty("referenceNumber").GetString());
        Assert.NotNull(detail.GetProperty("profileSnapshot").GetProperty("fullName").GetString());
        Assert.NotEmpty(detail.GetProperty("history").EnumerateArray());
    }

    [Fact]
    public async Task CreditCard_SubmitWithoutIncomeProof_IsRejected_ThenSucceedsAfterUpload()
    {
        var client = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "CC");
        await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/draft",
            new { fields = new { cardVariant = "Platinum", requestedLimit = "200000" } });

        var submitWithoutDocs = await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);
        Assert.Equal(HttpStatusCode.BadRequest, submitWithoutDocs.StatusCode);

        var upload = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/IncomeProof", BuildUploadBody(ValidPdfBytes));
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);

        var submit = await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);
        Assert.Equal(HttpStatusCode.NoContent, submit.StatusCode);
    }

    [Fact]
    public async Task BR04_Submit_WithUnverifiedEmail_IsRejected()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "Unverified Test User",
            email,
            mobileNumber = "9876500000",
            password = Password,
            acceptedTerms = true,
        });
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);

        await CompleteProfileAndKycAsync(client);
        var applicationId = await StartDraftAsync(client, "SAV");
        await client.PutAsJsonAsync($"/api/applications/{applicationId}/draft", new { fields = new { initialDepositAmount = "5000" } });

        var submit = await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);
        Assert.Equal(HttpStatusCode.BadRequest, submit.StatusCode);
    }

    [Fact]
    public async Task BR10_FourthReuploadOfTheSameDocumentType_IsRejected()
    {
        var client = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "CC");

        // 3 versions allowed...
        for (var i = 0; i < 3; i++)
        {
            var upload = await client.PostAsync(
                $"/api/applications/{applicationId}/documents/IncomeProof", BuildUploadBody(ValidPdfBytes));
            Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        }

        // ...the 4th is rejected.
        var fourth = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/IncomeProof", BuildUploadBody(ValidPdfBytes));
        Assert.Equal(HttpStatusCode.BadRequest, fourth.StatusCode);
    }

    [Fact]
    public async Task UploadingDocumentNotRequiredByTheProduct_IsRejected()
    {
        var client = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "SAV"); // SAV needs no product documents
        var upload = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/IncomeProof", BuildUploadBody(ValidPdfBytes));
        Assert.Equal(HttpStatusCode.BadRequest, upload.StatusCode);
    }

    [Fact]
    public async Task DeletingAProductDocument_WhileDraft_RemovesIt()
    {
        var client = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "CC");
        var upload = await client.PostAsync(
            $"/api/applications/{applicationId}/documents/IncomeProof", BuildUploadBody(ValidPdfBytes));
        var documentId = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("documentId").GetString();

        var delete = await client.DeleteAsync($"/api/applications/{applicationId}/documents/{documentId}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var detail = await (await client.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        var incomeProofDoc = detail.GetProperty("documents").EnumerateArray()
            .Single(d => d.GetProperty("documentType").GetString() == "IncomeProof");
        Assert.Null(incomeProofDoc.GetProperty("documentId").GetString());
    }

    [Fact]
    public async Task OnlyOneActiveApplicationPerProduct_SecondStartIsRejected()
    {
        var client = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "SAV");
        await client.PutAsJsonAsync($"/api/applications/{applicationId}/draft", new { fields = new { initialDepositAmount = "5000" } });
        await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);

        var secondStart = await client.PostAsJsonAsync("/api/applications/start", new { productCode = "SAV" });
        Assert.Equal(HttpStatusCode.Conflict, secondStart.StatusCode);
    }

    [Fact]
    public async Task Withdraw_SubmittedApplication_MovesToWithdrawn_AndCannotBeWithdrawnTwice()
    {
        var client = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "SAV");
        await client.PutAsJsonAsync($"/api/applications/{applicationId}/draft", new { fields = new { initialDepositAmount = "5000" } });
        await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);

        var withdraw = await client.PostAsync($"/api/applications/{applicationId}/withdraw", content: null);
        Assert.Equal(HttpStatusCode.NoContent, withdraw.StatusCode);

        var detail = await (await client.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Withdrawn", detail.GetProperty("status").GetString());

        var secondWithdraw = await client.PostAsync($"/api/applications/{applicationId}/withdraw", content: null);
        Assert.Equal(HttpStatusCode.Conflict, secondWithdraw.StatusCode);
    }

    [Fact]
    public async Task MyApplications_ListsWhatWasSubmitted()
    {
        var client = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "SAV");
        await client.PutAsJsonAsync($"/api/applications/{applicationId}/draft", new { fields = new { initialDepositAmount = "5000" } });
        await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);

        var list = await (await client.GetAsync("/api/applications")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(list.EnumerateArray(), a => Guid.Parse(a.GetProperty("id").GetString()!) == applicationId
            && a.GetProperty("status").GetString() == "Submitted");
    }

    [Fact]
    public async Task DownloadUrl_ForAnotherCustomersProductDocument_ReturnsNotFound()
    {
        var owner = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(owner);

        var applicationId = await StartDraftAsync(owner, "CC");
        var upload = await owner.PostAsync(
            $"/api/applications/{applicationId}/documents/IncomeProof", BuildUploadBody(ValidPdfBytes));
        var documentId = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("documentId").GetString();

        var ownUrl = await owner.GetAsync($"/api/applications/{applicationId}/documents/{documentId}/download-url");
        Assert.Equal(HttpStatusCode.OK, ownUrl.StatusCode);

        var stranger = await RegisterAndAuthenticateAsync();
        var strangerAttempt = await stranger.GetAsync($"/api/applications/{applicationId}/documents/{documentId}/download-url");
        Assert.Equal(HttpStatusCode.NotFound, strangerAttempt.StatusCode);
    }

    private sealed record LoginResponse(string AccessToken);
}
