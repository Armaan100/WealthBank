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

    private static async Task<Guid> RaiseTicketAsync(HttpClient client, string category = "Technical")
    {
        var response = await client.PostAsJsonAsync("/api/tickets", new
        {
            category,
            subject = "Can't upload my ID proof",
            description = "The upload keeps failing with an error.",
            linkedApplicationId = (Guid?)null,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return Guid.Parse(body.GetProperty("id").GetString()!);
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

    private sealed record LoginResponse(string AccessToken);
}
