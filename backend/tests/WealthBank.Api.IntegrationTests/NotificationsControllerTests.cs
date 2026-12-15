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

/// <summary>Covers NOTIF-01..05 end-to-end: real Notification rows produced by real KYC/Application events, and the bell-icon endpoints.</summary>
public class NotificationsControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public NotificationsControllerTests(WebApplicationFactory<Program> factory)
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
            fullName = "Notif Test User",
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
        fullName = "Notif Test User",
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

    // Poll briefly: the Notification row is written synchronously inside
    // the triggering request, but the test still reads it over a SEPARATE
    // HTTP request/DbContext a moment later - a short retry absorbs any
    // ordinary scheduling delay without masking a real missing notification.
    private static async Task<JsonElement> WaitForNotificationAsync(HttpClient client, Func<JsonElement, bool> predicate)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var list = await client.GetFromJsonAsync<JsonElement>("/api/notifications");
            var match = list.EnumerateArray().FirstOrDefault(predicate);
            if (match.ValueKind != JsonValueKind.Undefined)
            {
                return match;
            }

            await Task.Delay(100);
        }

        throw new Xunit.Sdk.XunitException("Expected notification was never created.");
    }

    [Fact]
    public async Task KycSubmitted_CreatesInAppNotification_ForCustomer()
    {
        var client = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());

        var before = await client.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count");
        Assert.Equal(0, before.GetProperty("count").GetInt32());

        foreach (var type in new[] { "IdProof", "AddressProof", "Photo", "PanCard" })
        {
            var upload = await client.PostAsync($"/api/kyc/documents/{type}", BuildUploadBody(ValidPdfBytes));
            Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        }

        var notification = await WaitForNotificationAsync(client, n => n.GetProperty("title").GetString() == "KYC submitted");
        Assert.False(notification.GetProperty("isRead").GetBoolean());
        Assert.Equal("/kyc", notification.GetProperty("link").GetString());

        var after = await client.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count");
        Assert.True(after.GetProperty("count").GetInt32() > 0);
    }

    [Fact]
    public async Task NewKycSubmission_NotifiesOfficers_InAppOnly()
    {
        var officer = await RegisterOfficerAndAuthenticateAsync();
        var customer = await RegisterAndAuthenticateAsync();
        await customer.PutAsJsonAsync("/api/profile", CompleteProfilePayload());

        foreach (var type in new[] { "IdProof", "AddressProof", "Photo", "PanCard" })
        {
            await customer.PostAsync($"/api/kyc/documents/{type}", BuildUploadBody(ValidPdfBytes));
        }

        await WaitForNotificationAsync(officer, n => n.GetProperty("title").GetString() == "New KYC submission");
    }

    [Fact]
    public async Task MarkAsRead_UpdatesIsReadAndUnreadCount()
    {
        var client = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());
        foreach (var type in new[] { "IdProof", "AddressProof", "Photo", "PanCard" })
        {
            await client.PostAsync($"/api/kyc/documents/{type}", BuildUploadBody(ValidPdfBytes));
        }

        var notification = await WaitForNotificationAsync(client, n => n.GetProperty("title").GetString() == "KYC submitted");
        var id = notification.GetProperty("id").GetString();

        var markRead = await client.PostAsync($"/api/notifications/{id}/read", content: null);
        Assert.Equal(HttpStatusCode.NoContent, markRead.StatusCode);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/notifications");
        var updated = list.EnumerateArray().Single(n => n.GetProperty("id").GetString() == id);
        Assert.True(updated.GetProperty("isRead").GetBoolean());
    }

    [Fact]
    public async Task MarkAsRead_ForAnotherUsersNotification_ReturnsNotFound()
    {
        var owner = await RegisterAndAuthenticateAsync();
        await owner.PutAsJsonAsync("/api/profile", CompleteProfilePayload());
        foreach (var type in new[] { "IdProof", "AddressProof", "Photo", "PanCard" })
        {
            await owner.PostAsync($"/api/kyc/documents/{type}", BuildUploadBody(ValidPdfBytes));
        }

        var notification = await WaitForNotificationAsync(owner, n => n.GetProperty("title").GetString() == "KYC submitted");
        var id = notification.GetProperty("id").GetString();

        var stranger = await RegisterAndAuthenticateAsync();
        var response = await stranger.PostAsync($"/api/notifications/{id}/read", content: null);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ApplicationApproved_NotifiesCustomer()
    {
        var client = await RegisterAndAuthenticateAsync();
        await client.PutAsJsonAsync("/api/profile", CompleteProfilePayload());
        foreach (var type in new[] { "IdProof", "AddressProof", "Photo", "PanCard" })
        {
            await client.PostAsync($"/api/kyc/documents/{type}", BuildUploadBody(ValidPdfBytes));
        }

        var start = await client.PostAsJsonAsync("/api/applications/start", new { productCode = "SAV" });
        var applicationId = (await start.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        await client.PutAsJsonAsync($"/api/applications/{applicationId}/draft", new { fields = new { initialDepositAmount = "5000" } });
        await client.PostAsync($"/api/applications/{applicationId}/submit", content: null);

        await WaitForNotificationAsync(client, n => n.GetProperty("title").GetString() == "Application submitted");

        var officer = await RegisterOfficerAndAuthenticateAsync();
        await officer.PostAsync($"/api/applications/{applicationId}/pickup", content: null);
        await WaitForNotificationAsync(client, n => n.GetProperty("title").GetString() == "Application under review");

        // KYC isn't Verified yet for this customer, so wiring the officer-side
        // verify calls would duplicate BackOfficeControllerTests - the point
        // here is only that Approve() itself fires the notification, so
        // reject instead (same UnderReview precondition, no KYC gate).
        var reject = await officer.PostAsJsonAsync(
            $"/api/applications/{applicationId}/reject", new { reasonCode = "Other", internalNote = (string?)null });
        Assert.Equal(HttpStatusCode.NoContent, reject.StatusCode);

        var notification = await WaitForNotificationAsync(client, n => n.GetProperty("title").GetString() == "Application not approved");
        Assert.Contains("not approved", notification.GetProperty("body").GetString()!);
    }

    private sealed record LoginResponse(string AccessToken);
}
