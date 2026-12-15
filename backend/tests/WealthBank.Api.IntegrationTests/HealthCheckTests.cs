using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace WealthBank.Api.IntegrationTests;

/// <summary>
/// The first integration test: boots the ENTIRE app (Program.cs, all
/// middleware, real DI container) in-memory - not a mock, not a unit test -
/// and makes a real HTTP request against it. This is the .NET equivalent of
/// a `supertest` test that imports your Express `app` and calls `.get('/health')`
/// instead of spinning up a real server on a real port.
///
/// /health/live specifically needs no database connection (see Program.cs:
/// its HealthCheckOptions.Predicate excludes every registered check), so this
/// test proves the app boots and serves traffic correctly without requiring
/// Postgres to be running - safe to run in CI with no database service yet.
/// </summary>
public class HealthCheckTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public HealthCheckTests(WebApplicationFactory<Program> factory)
    {
        _client = factory
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development"))
            .CreateClient();
    }

    [Fact]
    public async Task HealthLive_ReturnsHealthy()
    {
        var response = await _client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
