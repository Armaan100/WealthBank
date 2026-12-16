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

/// <summary>Covers TKT-01..07 end-to-end against the real database.</summary>
public class TicketsControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public TicketsControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
    }

    private const string Password = "Str0ng!Pass";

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
            fullName = "Ticket Test User",
            email,
            mobileNumber = "9876500000",
            password = Password,
            acceptedTerms = true,
        });

        // BR-04 requires a verified email to submit an application - StartApplicationAsync
        // needs this for customers, so confirm it directly rather than reading a real token
        // out of a mail server CI doesn't have.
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

    private async Task<HttpClient> RegisterAgentAndAuthenticateAsync()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { Email = email, UserName = email, EmailConfirmed = true };
            await userManager.CreateAsync(user, Password);
            await userManager.AddToRoleAsync(user, RoleNames.Agent);
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private static async Task<Guid> RaiseTicketAsync(HttpClient client, string category = "Technical", Guid? linkedApplicationId = null)
    {
        var response = await client.PostAsJsonAsync("/api/tickets", new
        {
            category,
            subject = "Can't upload my ID proof",
            description = "The upload keeps failing with an error.",
            linkedApplicationId,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return Guid.Parse(body.GetProperty("id").GetString()!);
    }

    private async Task<(HttpClient Client, Guid UserId)> RegisterOfficerAndAuthenticateAsync()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";
        Guid userId;

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { Email = email, UserName = email, EmailConfirmed = true };
            await userManager.CreateAsync(user, Password);
            await userManager.AddToRoleAsync(user, RoleNames.Officer);
            userId = user.Id;
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return (client, userId);
    }

    /// <summary>MustChangePassword is never set here (unlike the real seeded Main Admin), so this account can call admin-only endpoints immediately - same shortcut AdminControllerTests uses.</summary>
    private async Task<HttpClient> RegisterAdminAndAuthenticateAsync()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { Email = email, UserName = email, EmailConfirmed = true };
            await userManager.CreateAsync(user, Password);
            await userManager.AddToRoleAsync(user, RoleNames.Admin);
        }

        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var body = await login.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body!.AccessToken);
        return client;
    }

    private static object CompleteProfilePayload() => new
    {
        fullName = "Ticket Test User",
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

    /// <summary>
    /// Submitted (not just Draft) - AssignAsync's AssignOfficer rejects anything still in Draft
    /// status. Completes the profile and uploads all 4 KYC documents first since KYC-04 requires
    /// KYC >= Submitted before an application can be submitted at all (full verification, if
    /// needed for assignment, is a separate step via VerifyKycAsync afterward).
    /// </summary>
    private static async Task<Guid> StartApplicationAsync(HttpClient customer, string productCode = "SAV")
    {
        await customer.PutAsJsonAsync("/api/profile", CompleteProfilePayload());
        await UploadKycDocumentsAsync(customer);

        var start = await customer.PostAsJsonAsync("/api/applications/start", new { productCode });
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        var body = await start.Content.ReadFromJsonAsync<JsonElement>();
        var applicationId = Guid.Parse(body.GetProperty("id").GetString()!);

        await customer.PutAsJsonAsync($"/api/applications/{applicationId}/draft", new { fields = new { initialDepositAmount = "5000" } });
        var submit = await customer.PostAsync($"/api/applications/{applicationId}/submit", content: null);
        Assert.Equal(HttpStatusCode.NoContent, submit.StatusCode);

        return applicationId;
    }

    private static readonly byte[] ValidPdfBytes = "%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF"u8.ToArray();

    private static HttpContent BuildUploadBody(byte[] bytes, string contentType = "application/pdf")
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", "document.pdf");
        return form;
    }

    /// <summary>KYC-04: submitting an application only needs KYC >= Submitted - call this before StartApplicationAsync.</summary>
    private static async Task UploadKycDocumentsAsync(HttpClient customer)
    {
        foreach (var type in new[] { "IdProof", "AddressProof", "Photo", "PanCard" })
        {
            var upload = await customer.PostAsync($"/api/kyc/documents/{type}", BuildUploadBody(ValidPdfBytes));
            Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        }
    }

    /// <summary>ApplicationService.AssignAsync refuses to assign an application until the customer's overall KYC is Verified (stricter than submitting, BO-06) - call this after StartApplicationAsync, via the real assign/verify flow rather than poking the database directly.</summary>
    private static async Task VerifyKycAsync(Guid customerUserId, HttpClient admin, HttpClient kycOfficer, Guid kycOfficerUserId)
    {
        var assignKyc = await admin.PostAsJsonAsync($"/api/kyc/customers/{customerUserId}/assign", new { assigneeUserId = kycOfficerUserId });
        Assert.Equal(HttpStatusCode.NoContent, assignKyc.StatusCode);

        var kycStatus = await (await kycOfficer.GetAsync($"/api/kyc/customers/{customerUserId}/status")).Content.ReadFromJsonAsync<JsonElement>();
        foreach (var doc in kycStatus.GetProperty("documents").EnumerateArray())
        {
            var documentId = doc.GetProperty("documentId").GetString();
            var verify = await kycOfficer.PostAsync($"/api/kyc/documents/{documentId}/verify", content: null);
            Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        }
    }

    private static async Task<Guid> GetUserIdAsync(HttpClient client)
    {
        var me = await (await client.GetAsync("/api/auth/me")).Content.ReadFromJsonAsync<JsonElement>();
        return Guid.Parse(me.GetProperty("id").GetString()!);
    }

    [Fact]
    public async Task Raise_ThenCustomerSeesItInMyTickets()
    {
        var client = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(client);

        var list = await (await client.GetAsync("/api/tickets")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(list.EnumerateArray(), t => Guid.Parse(t.GetProperty("id").GetString()!) == ticketId
            && t.GetProperty("status").GetString() == "Open");
    }

    [Fact]
    public async Task AgentPicksUpAndReplies_CustomerSeesReply_NotInternalNote()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer);

        var agent = await RegisterAgentAndAuthenticateAsync();

        var queue = await (await agent.GetAsync("/api/tickets/queue")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(queue.EnumerateArray(), t => Guid.Parse(t.GetProperty("id").GetString()!) == ticketId);

        var pickUp = await agent.PostAsync($"/api/tickets/{ticketId}/pickup", content: null);
        Assert.Equal(HttpStatusCode.NoContent, pickUp.StatusCode);

        var internalNote = await agent.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/agent-messages", new { body = "Looks like a malware-scan false positive internally", isInternalNote = true });
        Assert.Equal(HttpStatusCode.NoContent, internalNote.StatusCode);

        var reply = await agent.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/agent-messages", new { body = "Please try a different file format.", isInternalNote = false });
        Assert.Equal(HttpStatusCode.NoContent, reply.StatusCode);

        var customerView = await (await customer.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("AwaitingCustomer", customerView.GetProperty("status").GetString());
        var customerMessages = customerView.GetProperty("messages").EnumerateArray().ToList();
        Assert.DoesNotContain(customerMessages, m => m.GetProperty("body").GetString()!.Contains("malware-scan"));
        Assert.Contains(customerMessages, m => m.GetProperty("body").GetString() == "Please try a different file format.");

        var agentView = await (await agent.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        var agentMessages = agentView.GetProperty("messages").EnumerateArray().ToList();
        Assert.Contains(agentMessages, m => m.GetProperty("body").GetString()!.Contains("malware-scan"));
    }

    [Fact]
    public async Task CustomerReply_MovesBackToInProgress()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer);
        var agent = await RegisterAgentAndAuthenticateAsync();
        await agent.PostAsync($"/api/tickets/{ticketId}/pickup", content: null);
        await agent.PostAsJsonAsync($"/api/tickets/{ticketId}/agent-messages", new { body = "Can you share a screenshot?", isInternalNote = false });

        var reply = await customer.PostAsJsonAsync($"/api/tickets/{ticketId}/messages", new { body = "Here it is attached elsewhere." });
        Assert.Equal(HttpStatusCode.NoContent, reply.StatusCode);

        var detail = await (await agent.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("InProgress", detail.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Resolve_ThenReopenWithinWindow_ThenCloseBlocksFurtherReplies()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer);
        var agent = await RegisterAgentAndAuthenticateAsync();
        await agent.PostAsync($"/api/tickets/{ticketId}/pickup", content: null);

        var resolve = await agent.PostAsync($"/api/tickets/{ticketId}/resolve", content: null);
        Assert.Equal(HttpStatusCode.NoContent, resolve.StatusCode);

        var afterResolve = await (await customer.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Resolved", afterResolve.GetProperty("status").GetString());
        Assert.True(afterResolve.GetProperty("canCustomerReply").GetBoolean());

        // TKT-03: a reply within the 7-day window reopens it.
        var reopen = await customer.PostAsJsonAsync($"/api/tickets/{ticketId}/messages", new { body = "Actually it's still broken." });
        Assert.Equal(HttpStatusCode.NoContent, reopen.StatusCode);

        var afterReopen = await (await customer.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("InProgress", afterReopen.GetProperty("status").GetString());

        var resolveAgain = await agent.PostAsync($"/api/tickets/{ticketId}/resolve", content: null);
        Assert.Equal(HttpStatusCode.NoContent, resolveAgain.StatusCode);

        var close = await agent.PostAsync($"/api/tickets/{ticketId}/close", content: null);
        Assert.Equal(HttpStatusCode.NoContent, close.StatusCode);

        var afterClose = await (await customer.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Closed", afterClose.GetProperty("status").GetString());
        Assert.False(afterClose.GetProperty("canCustomerReply").GetBoolean());

        var replyAfterClose = await customer.PostAsJsonAsync($"/api/tickets/{ticketId}/messages", new { body = "Hello?" });
        Assert.Equal(HttpStatusCode.Conflict, replyAfterClose.StatusCode);
    }

    [Fact]
    public async Task SetPriority_ByAgent_IsReflectedInQueue()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer);
        var agent = await RegisterAgentAndAuthenticateAsync();

        var setPriority = await agent.PutAsJsonAsync($"/api/tickets/{ticketId}/priority", new { priority = "Urgent" });
        Assert.Equal(HttpStatusCode.NoContent, setPriority.StatusCode);

        var queue = await (await agent.GetAsync("/api/tickets/queue?priority=Urgent")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(queue.EnumerateArray(), t => Guid.Parse(t.GetProperty("id").GetString()!) == ticketId);
    }

    [Fact]
    public async Task LinkedApplication_MustBelongToTheRequestingCustomer()
    {
        var owner = await RegisterAndAuthenticateAsync();
        await owner.PutAsJsonAsync("/api/profile", new
        {
            fullName = "Ticket Test User",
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
        });
        var start = await owner.PostAsJsonAsync("/api/applications/start", new { productCode = "SAV" });
        var applicationId = (await start.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();

        var stranger = await RegisterAndAuthenticateAsync();
        var response = await stranger.PostAsJsonAsync("/api/tickets", new
        {
            category = "Application",
            subject = "Status check",
            description = "What's happening with this application?",
            linkedApplicationId = applicationId,
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Queue_ForNonAgentCustomer_IsForbidden()
    {
        var client = await RegisterAndAuthenticateAsync();
        var response = await client.GetAsync("/api/tickets/queue");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Raise_LinkedToAnApplicationAlreadyAssignedToAnOfficer_RoutesStraightToThatOfficer()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var customerUserId = await GetUserIdAsync(customer);
        var applicationId = await StartApplicationAsync(customer);

        var (officer, officerUserId) = await RegisterOfficerAndAuthenticateAsync();
        var admin = await RegisterAdminAndAuthenticateAsync();
        await VerifyKycAsync(customerUserId, admin, officer, officerUserId);

        var assign = await admin.PostAsJsonAsync($"/api/applications/{applicationId}/assign", new { assigneeUserId = officerUserId });
        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);

        var ticketId = await RaiseTicketAsync(customer, category: "Application", linkedApplicationId: applicationId);

        // No pickup call anywhere - this asserts the ticket landed on the officer's plate
        // automatically, purely from the application already being assigned to them.
        var detail = await (await officer.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(officerUserId, Guid.Parse(detail.GetProperty("assignedAgentUserId").GetString()!));

        var myQueue = await (await officer.GetAsync("/api/tickets/queue?assignedToMe=true")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(myQueue.EnumerateArray(), t => Guid.Parse(t.GetProperty("id").GetString()!) == ticketId);
    }

    [Fact]
    public async Task Raise_LinkedToAnUnassignedApplication_FallsBackToTheOpenQueue()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var applicationId = await StartApplicationAsync(customer);

        var ticketId = await RaiseTicketAsync(customer, category: "Application", linkedApplicationId: applicationId);

        var detail = await (await customer.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("assignedAgentUserId").ValueKind);

        var (officer, _) = await RegisterOfficerAndAuthenticateAsync();
        var queue = await (await officer.GetAsync("/api/tickets/queue")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(queue.EnumerateArray(), t => Guid.Parse(t.GetProperty("id").GetString()!) == ticketId);
    }

    [Fact]
    public async Task Raise_AsKycDocumentsWithALinkedApplication_StillRoutesByKycAssignment_NotApplicationAssignment()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var customerUserId = await GetUserIdAsync(customer);
        var applicationId = await StartApplicationAsync(customer);

        var (applicationOfficer, applicationOfficerUserId) = await RegisterOfficerAndAuthenticateAsync();
        var (kycOfficer, kycOfficerUserId) = await RegisterOfficerAndAuthenticateAsync();
        var admin = await RegisterAdminAndAuthenticateAsync();

        await VerifyKycAsync(customerUserId, admin, kycOfficer, kycOfficerUserId);

        var assign = await admin.PostAsJsonAsync($"/api/applications/{applicationId}/assign", new { assigneeUserId = applicationOfficerUserId });
        Assert.Equal(HttpStatusCode.NoContent, assign.StatusCode);

        var ticketId = await RaiseTicketAsync(customer, category: "KycDocuments", linkedApplicationId: applicationId);

        var detail = await (await kycOfficer.GetAsync($"/api/tickets/{ticketId}")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(kycOfficerUserId, Guid.Parse(detail.GetProperty("assignedAgentUserId").GetString()!));

        var applicationOfficerQueue = await (await applicationOfficer.GetAsync("/api/tickets/queue?assignedToMe=true"))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.DoesNotContain(applicationOfficerQueue.EnumerateArray(), t => Guid.Parse(t.GetProperty("id").GetString()!) == ticketId);
    }

    private sealed record LoginResponse(string AccessToken);
}
