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

/// <summary>Covers ADM-01..03 and AUTH-09 end-to-end against the real database and Mailpit.</summary>
public class AdminControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AdminControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
    }

    private const string Password = "Str0ng!Pass";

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

    /// <summary>
    /// Exercises the REAL path end-to-end: Main Admin creates the SubAdmin via
    /// the API, the temp password is read back from Mailpit (same as a real
    /// recipient would), logs in, and changes the password (AUTH-09) to get a
    /// token that isn't blocked by MustChangePasswordMiddleware.
    /// </summary>
    private async Task<(HttpClient Client, Guid UserId, string Email)> CreateAndAuthenticateSubAdminAsync(HttpClient mainAdmin)
    {
        var email = $"{Guid.NewGuid():N}@example.com";
        var create = await mainAdmin.PostAsJsonAsync("/api/admin/staff", new { fullName = "Sub Admin", email, role = "SubAdmin" });
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        var userId = Guid.Parse((await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!);

        var temporaryPassword = await ReadTemporaryPasswordFromMailpitAsync(email);
        var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = temporaryPassword });
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", loginBody.GetProperty("accessToken").GetString());

        var changePassword = await client.PostAsJsonAsync(
            "/api/auth/change-password", new { currentPassword = temporaryPassword, newPassword = "NewStr0ng!Pass" });
        var changeBody = await changePassword.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", changeBody.GetProperty("accessToken").GetString());

        return (client, userId, email);
    }

    [Fact]
    public async Task MainAdmin_CanCreateSubAdmin_WhoCanThenCreateOfficerOrAgent_ButNotAnotherSubAdmin()
    {
        var mainAdmin = await RegisterAdminAndAuthenticateAsync();
        var (subAdmin, _, subAdminEmail) = await CreateAndAuthenticateSubAdminAsync(mainAdmin);

        // A SubAdmin CAN create front-line staff...
        var officerEmail = $"{Guid.NewGuid():N}@example.com";
        var createOfficer = await subAdmin.PostAsJsonAsync(
            "/api/admin/staff", new { fullName = "Sub's Officer", email = officerEmail, role = "Officer" });
        Assert.Equal(HttpStatusCode.OK, createOfficer.StatusCode);

        // ...but NOT another SubAdmin or an Admin - that's Main Admin-only.
        var attemptSubAdmin = await subAdmin.PostAsJsonAsync(
            "/api/admin/staff", new { fullName = "Should Fail", email = $"{Guid.NewGuid():N}@example.com", role = "SubAdmin" });
        Assert.Equal(HttpStatusCode.BadRequest, attemptSubAdmin.StatusCode);

        var attemptAdmin = await subAdmin.PostAsJsonAsync(
            "/api/admin/staff", new { fullName = "Should Fail", email = $"{Guid.NewGuid():N}@example.com", role = "Admin" });
        Assert.Equal(HttpStatusCode.BadRequest, attemptAdmin.StatusCode);

        // The SubAdmin's own staff list shows the officer it created, but
        // never itself or the Main Admin.
        var subAdminStaffList = await (await subAdmin.GetAsync("/api/admin/staff")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(subAdminStaffList.EnumerateArray(), s => s.GetProperty("email").GetString() == officerEmail);
        Assert.DoesNotContain(subAdminStaffList.EnumerateArray(), s => s.GetProperty("email").GetString() == subAdminEmail);

        // The Main Admin sees everyone: the SubAdmin AND the officer it created.
        var mainAdminStaffList = await (await mainAdmin.GetAsync("/api/admin/staff")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(mainAdminStaffList.EnumerateArray(), s => s.GetProperty("email").GetString() == subAdminEmail);
        Assert.Contains(mainAdminStaffList.EnumerateArray(), s => s.GetProperty("email").GetString() == officerEmail);
    }

    [Fact]
    public async Task SubAdmin_CannotDeactivateOrReactivateStaffItDidNotCreate()
    {
        var mainAdmin = await RegisterAdminAndAuthenticateAsync();
        var (subAdmin, _, _) = await CreateAndAuthenticateSubAdminAsync(mainAdmin);

        // An officer created directly by the Main Admin, not by this SubAdmin.
        var officerEmail = $"{Guid.NewGuid():N}@example.com";
        var createOfficer = await mainAdmin.PostAsJsonAsync(
            "/api/admin/staff", new { fullName = "Main Admin's Officer", email = officerEmail, role = "Officer" });
        var officerId = (await createOfficer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();

        var attempt = await subAdmin.PostAsync($"/api/admin/staff/{officerId}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.Forbidden, attempt.StatusCode);

        // Main Admin, unaffected by that scoping, can deactivate anyone.
        var mainAdminDeactivate = await mainAdmin.PostAsync($"/api/admin/staff/{officerId}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.NoContent, mainAdminDeactivate.StatusCode);
    }

    [Fact]
    public async Task SubAdmin_AuditLogAndDashboard_AreScopedToWhatTheyCreated()
    {
        var mainAdmin = await RegisterAdminAndAuthenticateAsync();
        var (subAdmin, _, subAdminEmail) = await CreateAndAuthenticateSubAdminAsync(mainAdmin);

        // The SubAdmin's own audit log includes its own actions (e.g. the
        // password change it just did)...
        var subAdminAuditLog = await (await subAdmin.GetAsync("/api/admin/audit-log")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(subAdminAuditLog.EnumerateArray(), e => e.GetProperty("actorEmail").GetString() == subAdminEmail);

        // ...but never the Main Admin's own Staff.Created entry for creating THIS SubAdmin,
        // since that action's actor was the Main Admin, not the SubAdmin.
        Assert.DoesNotContain(
            subAdminAuditLog.EnumerateArray(),
            e => e.GetProperty("action").GetString() == "Staff.Created" && (e.GetProperty("details").GetString() ?? "").Contains(subAdminEmail));

        // Dashboard never errors for a SubAdmin even with nothing assigned to their staff yet.
        var dashboard = await subAdmin.GetAsync("/api/admin/dashboard");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
    }

    [Fact]
    public async Task CreateStaffUser_ThenLoginsWithMustChangePassword_AndIsBlockedUntilChanged()
    {
        var admin = await RegisterAdminAndAuthenticateAsync();
        var staffEmail = $"{Guid.NewGuid():N}@example.com";

        var create = await admin.PostAsJsonAsync("/api/admin/staff", new { fullName = "New Officer", email = staffEmail, role = "Officer" });
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);

        var staffList = await (await admin.GetAsync("/api/admin/staff")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(staffList.EnumerateArray(), s => s.GetProperty("email").GetString() == staffEmail);

        // AUTH-09: no real HTTP path ever reveals the temp password except
        // the email, so read it back the same way the "real" recipient would.
        var temporaryPassword = await ReadTemporaryPasswordFromMailpitAsync(staffEmail);

        var staffClient = _factory.CreateClient();
        var login = await staffClient.PostAsJsonAsync("/api/auth/login", new { email = staffEmail, password = temporaryPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var loginBody = await login.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(loginBody.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());

        var accessToken = loginBody.GetProperty("accessToken").GetString();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        // Blocked from ordinary endpoints until the password is changed.
        // (/api/applications/queue, not /api/tickets/queue - this staff
        // user is an Officer, who has no role-based access to the ticket
        // queue at all, which would make that 403 ambiguous with THIS one.)
        var blocked = await staffClient.GetAsync("/api/applications/queue");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);

        // /auth/me must keep working - it's how the frontend even knows to redirect.
        var me = await staffClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        var changePassword = await staffClient.PostAsJsonAsync(
            "/api/auth/change-password", new { currentPassword = temporaryPassword, newPassword = "NewStr0ng!Pass" });
        Assert.Equal(HttpStatusCode.OK, changePassword.StatusCode);
        var changeBody = await changePassword.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(changeBody.GetProperty("user").GetProperty("mustChangePassword").GetBoolean());

        var newAccessToken = changeBody.GetProperty("accessToken").GetString();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", newAccessToken);

        var noLongerBlocked = await staffClient.GetAsync("/api/applications/queue");
        Assert.Equal(HttpStatusCode.OK, noLongerBlocked.StatusCode);
    }

    [Fact]
    public async Task DeactivateStaffUser_BlocksLogin_ReactivateRestoresIt()
    {
        var admin = await RegisterAdminAndAuthenticateAsync();
        var staffEmail = $"{Guid.NewGuid():N}@example.com";
        var create = await admin.PostAsJsonAsync("/api/admin/staff", new { fullName = "Temp Agent", email = staffEmail, role = "Agent" });
        var userId = (await create.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
        var temporaryPassword = await ReadTemporaryPasswordFromMailpitAsync(staffEmail);

        var deactivate = await admin.PostAsync($"/api/admin/staff/{userId}/deactivate", content: null);
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);

        var blockedLogin = await _factory.CreateClient().PostAsJsonAsync(
            "/api/auth/login", new { email = staffEmail, password = temporaryPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, blockedLogin.StatusCode);

        var reactivate = await admin.PostAsync($"/api/admin/staff/{userId}/reactivate", content: null);
        Assert.Equal(HttpStatusCode.NoContent, reactivate.StatusCode);

        var workingLogin = await _factory.CreateClient().PostAsJsonAsync(
            "/api/auth/login", new { email = staffEmail, password = temporaryPassword });
        Assert.Equal(HttpStatusCode.OK, workingLogin.StatusCode);
    }

    [Fact]
    public async Task CreateStaffUser_WithCustomerRole_IsRejected()
    {
        var admin = await RegisterAdminAndAuthenticateAsync();
        var response = await admin.PostAsJsonAsync(
            "/api/admin/staff", new { fullName = "Should Fail", email = $"{Guid.NewGuid():N}@example.com", role = "Customer" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Dashboard_ReturnsMetrics()
    {
        var admin = await RegisterAdminAndAuthenticateAsync();
        var response = await admin.GetAsync("/api/admin/dashboard");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.TryGetProperty("applicationsByStatus", out _));
        Assert.True(body.TryGetProperty("slaBreachCount", out _));
        Assert.True(body.TryGetProperty("openTicketCount", out _));
    }

    [Fact]
    public async Task AuditLog_RecordsLoginSuccessAndFailure()
    {
        var admin = await RegisterAdminAndAuthenticateAsync();

        await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = "no-such-user@example.com", password = "whatever" });

        var auditLog = await (await admin.GetAsync("/api/admin/audit-log?action=Login.Failure")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(auditLog.EnumerateArray(), e => e.GetProperty("actorEmail").GetString() == "no-such-user@example.com");
    }

    [Fact]
    public async Task AdminEndpoints_ForNonAdminStaff_AreForbidden()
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

        var response = await client.GetAsync("/api/admin/staff");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// Mailpit's own API, read directly - the same "real inbox, not a mock"
    /// verification pattern already used for every other email-sending
    /// feature in this suite. The temp password is the one piece of this
    /// email that's genuinely sensitive, so this is the only place a test
    /// ever reads it - never logged, never returned by any API response.
    /// </summary>
    private static async Task<string> ReadTemporaryPasswordFromMailpitAsync(string toEmail)
    {
        using var mailpitClient = new HttpClient { BaseAddress = new Uri("http://localhost:8025") };

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var messages = await mailpitClient.GetFromJsonAsync<JsonElement>($"/api/v1/messages?limit=25");
            foreach (var message in messages.GetProperty("messages").EnumerateArray())
            {
                if (message.GetProperty("To").EnumerateArray().Any(t => t.GetProperty("Address").GetString() == toEmail))
                {
                    var id = message.GetProperty("ID").GetString();
                    var full = await mailpitClient.GetFromJsonAsync<JsonElement>($"/api/v1/message/{id}");
                    var html = full.GetProperty("HTML").GetString()!;
                    var marker = "Temporary password: <strong>";
                    var start = html.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
                    var end = html.IndexOf("</strong>", start, StringComparison.Ordinal);
                    return html[start..end];
                }
            }

            await Task.Delay(200);
        }

        throw new Xunit.Sdk.XunitException("Staff-creation email never arrived in Mailpit.");
    }

    private sealed record LoginResponse(string AccessToken);
}
