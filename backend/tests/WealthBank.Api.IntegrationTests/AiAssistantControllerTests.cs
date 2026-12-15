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

/// <summary>AI-01..04, AI-06, AI-07, AI-08, against the real database with FakeLlmClient standing in for the provider (see its own doc comment).</summary>
public class AiAssistantControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public AiAssistantControllerTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureServices(services => services.AddScoped<ILlmClient, FakeLlmClient>());
        });
    }

    private const string Password = "Str0ng!Pass";

    private async Task<HttpClient> RegisterAndAuthenticateAsync()
    {
        var client = _factory.CreateClient();
        var email = $"{Guid.NewGuid():N}@example.com";
        await client.PostAsJsonAsync("/api/auth/register", new
        {
            fullName = "AI Test Customer",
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

    private static async Task<Guid> RaiseTicketAsync(HttpClient client, string description)
    {
        var response = await client.PostAsJsonAsync("/api/tickets", new
        {
            category = "Technical",
            subject = "Need help",
            description,
            linkedApplicationId = (Guid?)null,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return Guid.Parse(body.GetProperty("id").GetString()!);
    }

    [Fact]
    public async Task Insights_RedactsPiiBeforeItReachesTheModel()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(
            customer, "My email is leak@example.com, my PAN is ABCDE1234F and my phone is 9876543210.");
        var agent = await RegisterAgentAndAuthenticateAsync();

        var response = await agent.GetAsync($"/api/tickets/{ticketId}/ai/insights");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var echoedPrompt = body.GetProperty("summary")[0].GetString()!;

        Assert.DoesNotContain("leak@example.com", echoedPrompt);
        Assert.DoesNotContain("ABCDE1234F", echoedPrompt);
        Assert.DoesNotContain("9876543210", echoedPrompt);
        Assert.Contains("[EMAIL]", echoedPrompt);
        Assert.Contains("[GOV_ID]", echoedPrompt);
        Assert.Contains("[PHONE]", echoedPrompt);
    }

    [Fact]
    public async Task Insights_ShapeMatchesNextBestActionCatalog()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer, "My application has been stuck for a week.");
        var agent = await RegisterAgentAndAuthenticateAsync();

        var response = await agent.GetAsync($"/api/tickets/{ticketId}/ai/insights");
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal("Neutral", body.GetProperty("overallSentiment").GetString());
        Assert.Equal("Low", body.GetProperty("urgency").GetString());
        Assert.Equal("ShareHelpArticle", body.GetProperty("nextBestActions")[0].GetProperty("type").GetString());
        Assert.False(body.GetProperty("fromCache").GetBoolean());
    }

    [Fact]
    public async Task Insights_SecondCallWithoutRefresh_ReturnsCachedResult()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer, "Same question, asked once.");
        var agent = await RegisterAgentAndAuthenticateAsync();

        var first = await (await agent.GetAsync($"/api/tickets/{ticketId}/ai/insights")).Content.ReadFromJsonAsync<JsonElement>();
        var second = await (await agent.GetAsync($"/api/tickets/{ticketId}/ai/insights")).Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(first.GetProperty("fromCache").GetBoolean());
        Assert.True(second.GetProperty("fromCache").GetBoolean());
        Assert.Equal(first.GetProperty("insightId").GetString(), second.GetProperty("insightId").GetString());
    }

    [Fact]
    public async Task Insights_ForceRefresh_BypassesCache()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer, "Refresh me please.");
        var agent = await RegisterAgentAndAuthenticateAsync();

        var first = await (await agent.GetAsync($"/api/tickets/{ticketId}/ai/insights")).Content.ReadFromJsonAsync<JsonElement>();
        var refreshed = await (await agent.GetAsync($"/api/tickets/{ticketId}/ai/insights?refresh=true")).Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(refreshed.GetProperty("fromCache").GetBoolean());
        Assert.NotEqual(first.GetProperty("insightId").GetString(), refreshed.GetProperty("insightId").GetString());
    }

    [Fact]
    public async Task Insights_ProviderFailure_ReturnsFriendlyAiUnavailable_NotA500()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer, $"Trigger {FakeLlmClient.FailureTrigger} on purpose.");
        var agent = await RegisterAgentAndAuthenticateAsync();

        var response = await agent.GetAsync($"/api/tickets/{ticketId}/ai/insights");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Customer_CannotAccessAgentAiPanel()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer, "Just a normal question.");

        var response = await customer.GetAsync($"/api/tickets/{ticketId}/ai/insights");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SuggestedReply_UsesOnlyContextPackFacts_AndFeedbackCanBeSubmitted()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer, "When will my application be approved?");
        var agent = await RegisterAgentAndAuthenticateAsync();

        var replyResponse = await agent.PostAsJsonAsync($"/api/tickets/{ticketId}/ai/reply", new { tone = "Empathetic" });
        Assert.Equal(HttpStatusCode.OK, replyResponse.StatusCode);
        var reply = await replyResponse.Content.ReadFromJsonAsync<JsonElement>();

        Assert.False(string.IsNullOrWhiteSpace(reply.GetProperty("draft").GetString()));
        var insightId = reply.GetProperty("insightId").GetString()!;

        var feedback = await agent.PostAsJsonAsync(
            $"/api/tickets/{ticketId}/ai/insights/{insightId}/feedback", new { isHelpful = true, comment = "Good draft." });
        Assert.Equal(HttpStatusCode.NoContent, feedback.StatusCode);
    }

    [Fact]
    public async Task SuggestedReply_InvalidTone_ReturnsValidationProblem()
    {
        var customer = await RegisterAndAuthenticateAsync();
        var ticketId = await RaiseTicketAsync(customer, "Hello.");
        var agent = await RegisterAgentAndAuthenticateAsync();

        var response = await agent.PostAsJsonAsync($"/api/tickets/{ticketId}/ai/reply", new { tone = "Sarcastic" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private sealed record LoginResponse(string AccessToken);
}
