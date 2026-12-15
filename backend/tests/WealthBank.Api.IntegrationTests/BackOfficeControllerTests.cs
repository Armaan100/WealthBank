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

/// <summary>Covers BO-01..09: officer review of applications, end-to-end against the real database and LocalStack S3.</summary>
public class BackOfficeControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public BackOfficeControllerTests(WebApplicationFactory<Program> factory)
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

    private async Task<(HttpClient Client, Guid UserId)> RegisterAndAuthenticateAsync()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "BO Test User",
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

        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var userId = Guid.Parse(me.GetProperty("id").GetString()!);
        return (client, userId);
    }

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
        fullName = "BO Test User",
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

    /// <summary>A Credit Card application submitted but not yet picked up - needs income proof, so BO-04's document review path is exercised too.</summary>
    private async Task<(HttpClient Customer, Guid CustomerUserId, Guid ApplicationId)> SubmitCreditCardApplicationAsync()
    {
        var (client, userId) = await RegisterAndAuthenticateAsync();
        await CompleteProfileAndKycAsync(client);

        var applicationId = await StartDraftAsync(client, "CC");
        await client.PutAsJsonAsync(
            $"/api/applications/{applicationId}/draft", new { fields = new { cardVariant = "Platinum", requestedLimit = "200000" } });
        await client.PostAsync($"/api/applications/{applicationId}/documents/IncomeProof", BuildUploadBody(ValidPdfBytes));
        var submit = await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);
        Assert.Equal(HttpStatusCode.NoContent, submit.StatusCode);

        return (client, userId, applicationId);
    }

    [Fact]
    public async Task Queue_ListsSubmittedApplications_AndRespectsStatusFilter()
    {
        var (_, _, applicationId) = await SubmitCreditCardApplicationAsync();
        var officer = await RegisterOfficerAndAuthenticateAsync();

        var queue = await (await officer.GetAsync("/api/applications/queue")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(queue.EnumerateArray(), e => Guid.Parse(e.GetProperty("id").GetString()!) == applicationId);

        var filtered = await (await officer.GetAsync("/api/applications/queue?status=UnderReview"))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.DoesNotContain(filtered.EnumerateArray(), e => Guid.Parse(e.GetProperty("id").GetString()!) == applicationId);
    }

    [Fact]
    public async Task Queue_ForNonOfficerCustomer_IsForbidden()
    {
        var (client, _) = await RegisterAndAuthenticateAsync();
        var response = await client.GetAsync("/api/applications/queue");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PickUp_MovesToUnderReview_AndAssignsOfficer_SecondPickUpConflicts()
    {
        var (_, _, applicationId) = await SubmitCreditCardApplicationAsync();
        var officer = await RegisterOfficerAndAuthenticateAsync();

        var pickUp = await officer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);
        Assert.Equal(HttpStatusCode.NoContent, pickUp.StatusCode);

        var secondPickUp = await officer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);
        Assert.Equal(HttpStatusCode.Conflict, secondPickUp.StatusCode);

        var detail = await (await officer.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("UnderReview", detail.GetProperty("status").GetString());
        Assert.NotNull(detail.GetProperty("assignedOfficerUserId").GetString());
    }

    [Fact]
    public async Task Approve_WithoutKycVerifiedOrDocumentsVerified_IsRejected_ThenSucceedsOnceBothAreDone()
    {
        var (customer, customerUserId, applicationId) = await SubmitCreditCardApplicationAsync();
        var officer = await RegisterOfficerAndAuthenticateAsync();
        await officer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);

        var tooEarly = await officer.PostAsync($"/api/applications/{applicationId}/approve", content: null);
        Assert.Equal(HttpStatusCode.BadRequest, tooEarly.StatusCode);

        // Verify the product document (BO-04).
        var detail = await (await officer.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        var incomeProofId = detail.GetProperty("documents").EnumerateArray()
            .Single(d => d.GetProperty("documentType").GetString() == "IncomeProof").GetProperty("documentId").GetString();
        var verifyDoc = await officer.PostAsync($"/api/applications/{applicationId}/documents/{incomeProofId}/verify", content: null);
        Assert.Equal(HttpStatusCode.NoContent, verifyDoc.StatusCode);

        var stillMissingKyc = await officer.PostAsync($"/api/applications/{applicationId}/approve", content: null);
        Assert.Equal(HttpStatusCode.BadRequest, stillMissingKyc.StatusCode);

        // Verify all 4 KYC documents for this customer (BO-09: can be done from the KYC queue).
        var kycStatus = await (await officer.GetAsync($"/api/kyc/customers/{customerUserId}/status")).Content.ReadFromJsonAsync<JsonElement>();
        foreach (var doc in kycStatus.GetProperty("documents").EnumerateArray())
        {
            var documentId = doc.GetProperty("documentId").GetString();
            var verify = await officer.PostAsync($"/api/kyc/documents/{documentId}/verify", content: null);
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }

        var approve = await officer.PostAsync($"/api/applications/{applicationId}/approve", content: null);
        Assert.Equal(HttpStatusCode.NoContent, approve.StatusCode);

        var finalDetail = await (await customer.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Approved", finalDetail.GetProperty("status").GetString());
    }

    [Fact]
    public async Task RejectApplication_ShowsCustomerFriendlyCategory_NotRawCodeOrInternalNote()
    {
        var (customer, _, applicationId) = await SubmitCreditCardApplicationAsync();
        var officer = await RegisterOfficerAndAuthenticateAsync();
        await officer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);

        var reject = await officer.PostAsJsonAsync(
            $"/api/applications/{applicationId}/reject",
            new { reasonCode = "EligibilityNotMet", internalNote = "Income doesn't check out against bank statement" });
        Assert.Equal(HttpStatusCode.NoContent, reject.StatusCode);

        var customerView = await (await customer.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Rejected", customerView.GetProperty("status").GetString());
        var lastEntry = customerView.GetProperty("history").EnumerateArray().Last();
        Assert.Equal("Eligibility criteria not met.", lastEntry.GetProperty("comment").GetString());
        Assert.False(lastEntry.TryGetProperty("internalNote", out _));
        Assert.False(customerView.TryGetProperty("rejectionReasonCode", out _));

        var officerView = await (await officer.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("EligibilityNotMet", officerView.GetProperty("rejectionReasonCode").GetString());
        var officerLastEntry = officerView.GetProperty("history").EnumerateArray().Last();
        Assert.Contains("bank statement", officerLastEntry.GetProperty("internalNote").GetString());
    }

    [Fact]
    public async Task RequestDocuments_MovesToDocumentsRequired_ThenCustomerReuploadsAndResubmits()
    {
        var (customer, _, applicationId) = await SubmitCreditCardApplicationAsync();
        var officer = await RegisterOfficerAndAuthenticateAsync();
        await officer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);

        var request = await officer.PostAsJsonAsync(
            $"/api/applications/{applicationId}/request-documents", new { comment = "Income proof is blurry - please re-upload." });
        Assert.Equal(HttpStatusCode.NoContent, request.StatusCode);

        var afterRequest = await (await customer.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("DocumentsRequired", afterRequest.GetProperty("status").GetString());

        // DOC-01 re-opened: the customer can upload again while DocumentsRequired.
        var reupload = await customer.PostAsync($"/api/applications/{applicationId}/documents/IncomeProof", BuildUploadBody(ValidPdfBytes));
        Assert.Equal(HttpStatusCode.OK, reupload.StatusCode);

        var resubmit = await customer.PostAsync($"/api/applications/{applicationId}/resubmit", content: null);
        Assert.Equal(HttpStatusCode.NoContent, resubmit.StatusCode);

        var finalDetail = await (await customer.GetAsync($"/api/applications/{applicationId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("UnderReview", finalDetail.GetProperty("status").GetString());
    }

    [Fact]
    public async Task ApproveOrReject_ByAnOfficerTheApplicationIsNotAssignedTo_IsForbidden()
    {
        var (_, _, applicationId) = await SubmitCreditCardApplicationAsync();
        var firstOfficer = await RegisterOfficerAndAuthenticateAsync();
        var secondOfficer = await RegisterOfficerAndAuthenticateAsync();

        var pickUp = await firstOfficer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);
        Assert.Equal(HttpStatusCode.NoContent, pickUp.StatusCode);

        // BR-07: an officer can act only on applications assigned to them.
        var approveBySecond = await secondOfficer.PostAsync($"/api/applications/{applicationId}/approve", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, approveBySecond.StatusCode);

        var rejectBySecond = await secondOfficer.PostAsJsonAsync(
            $"/api/applications/{applicationId}/reject", new { reasonCode = "Other", internalNote = (string?)null });
        Assert.Equal(HttpStatusCode.Forbidden, rejectBySecond.StatusCode);

        var requestDocsBySecond = await secondOfficer.PostAsJsonAsync(
            $"/api/applications/{applicationId}/request-documents", new { comment = "Please re-upload." });
        Assert.Equal(HttpStatusCode.Forbidden, requestDocsBySecond.StatusCode);
    }

    [Fact]
    public async Task PickUp_ByNonOfficerCustomer_IsForbidden()
    {
        var (customer, _, applicationId) = await SubmitCreditCardApplicationAsync();
        var response = await customer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task BR14_OfficerCannotPickUpOrApproveTheirOwnAccountsApplication()
    {
        // Identity's unique-email constraint (and AdminService refusing to
        // create staff for an email that already has an account) means the
        // only way a single person ends up as both customer and officer is
        // the SAME Identity user id holding both - simulated here by adding
        // the Officer role directly to an already-registered customer.
        var (customer, customerUserId, applicationId) = await SubmitCreditCardApplicationAsync();

        var email = (await customer.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("email").GetString();
        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByIdAsync(customerUserId.ToString());
            await userManager.AddToRoleAsync(user!, RoleNames.Officer);
        }

        // The role claim is baked into the JWT at login, so a fresh login is
        // needed to pick up the just-added Officer role.
        var login = await customer.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        customer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);

        var pickUp = await customer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, pickUp.StatusCode);
    }

    private sealed record LoginResponse(string AccessToken);
}
