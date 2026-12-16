using System.Text;
using Amazon.Extensions.Configuration.SystemsManager;
using Amazon.S3;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Serilog;
using WealthBank.Api.Middleware;
using WealthBank.Api.RateLimiting;
using WealthBank.Application;
using WealthBank.Infrastructure;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Storage;

// --- Bootstrap logger -------------------------------------------------------
// A minimal logger that only writes to the console. It exists purely to catch
// and report any failure that happens BEFORE configuration is loaded (e.g. a
// broken appsettings.json). Program.cs then replaces it with the real,
// fully-configured logger a few lines down.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // AWS only - local dev keeps using user-secrets (see explain/02, Phase 5).
    // Each "/" in a parameter name becomes a ":" level, so the rest of the
    // code reads e.g. Jwt:SigningKey exactly as it does locally.
    if (builder.Environment.IsProduction())
    {
        builder.Configuration.AddSystemsManager("/wealthbank/prod/");
    }

    // Replace the bootstrap logger with one built from appsettings.json /
    // environment variables (log level, output format, etc. become config,
    // not hard-coded values) - the same idea as swapping a basic console.log
    // setup for a configured `morgan`/`winston` instance.
    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddControllers();

    // OpenAPI document generation (the data) + Scalar (the interactive page
    // that reads it) - this project's equivalent of Swagger UI.
    builder.Services.AddOpenApi();

    // Global error handling: every unhandled exception is caught by
    // GlobalExceptionHandler and turned into a uniform ProblemDetails (RFC 7807)
    // JSON response - never a raw stack trace to the client.
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
    builder.Services.AddProblemDetails();

    // Registers AppDbContext (Npgsql + snake_case naming), the Postgres
    // health check that /health/ready reads below, and ASP.NET Identity
    // (UserManager, password/lockout policy). See
    // WealthBank.Infrastructure/DependencyInjection.cs for what this actually does.
    builder.Services.AddInfrastructure(builder.Configuration);

    // Registers FluentValidation validators (e.g. RegisterCustomerRequestValidator)
    // from the Application assembly.
    builder.Services.AddApplication();

    // Read once here (not via DI/IOptions) because this is one-time startup
    // wiring, not something resolved per-request. JwtTokenGenerator
    // (Infrastructure) reads the SAME "Jwt" config section separately via
    // IOptions<JwtOptions> - this just configures the side that VALIDATES
    // tokens, matching the side that ISSUES them.
    var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
        ?? throw new InvalidOperationException("The 'Jwt' configuration section is missing.");
    if (Encoding.UTF8.GetByteCount(jwtOptions.SigningKey) < 32)
    {
        throw new InvalidOperationException(
            "Jwt:SigningKey must be at least 32 bytes (256 bits) - a weak key is crackable by brute force.");
    }

    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Issuer,
                ValidateAudience = true,
                ValidAudience = jwtOptions.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
                ValidateLifetime = true,
                // The default 5-minute allowance would let an "expired" 15-minute
                // token keep working for up to 5 extra minutes - defeats the
                // point of a short-lived access token. 30s just tolerates
                // normal clock drift between machines.
                ClockSkew = TimeSpan.FromSeconds(30),
            };

            // NOTIF-03: a browser's WebSocket/SignalR connection can't set
            // a normal Authorization header, so the client sends the access
            // token as a query string parameter instead - this is what lets
            // the JWT handler validate it from there too, only for the hub
            // path (every normal HTTP request still authenticates the usual
            // way, via the header).
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken = context.Request.Query["access_token"];
                    if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    {
                        context.Token = accessToken;
                    }

                    return Task.CompletedTask;
                },
            };
        });

    builder.Services.AddAuthorization();

    builder.Services.AddApiRateLimiting();

    // Cross-origin only in the Cloudflare Pages + api.<domain> setup (see
    // explain/04-cloudflare-pivot.md) - frontend and API are on different
    // hostnames there, unlike the original CloudFront design where they
    // shared one origin and no CORS was needed at all. AllowCredentials is
    // required so the browser will still send the HttpOnly refresh cookie.
    var corsAllowedOrigin = builder.Configuration["Cors:AllowedOrigin"];
    builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
    {
        if (!string.IsNullOrEmpty(corsAllowedOrigin))
        {
            policy.WithOrigins(corsAllowedOrigin).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
        }
    }));

    var app = builder.Build();

    // Idempotent: creates the Customer/Officer/Admin roles if they don't
    // already exist. Safe to run on every start-up (see RoleSeeder.cs).
    using (var scope = app.Services.CreateScope())
    {
        await RoleSeeder.SeedAsync(scope.ServiceProvider);

        // ADM-01: the one bootstrap Admin account - without this a fresh
        // database has no way to reach the Admin/SubAdmin hierarchy at all.
        await MainAdminSeeder.SeedAsync(scope.ServiceProvider);

        // Only actually does anything against LocalStack (see
        // S3BucketInitializer's doc comment) - a no-op in real AWS, where
        // the bucket is provisioned by infrastructure-as-code instead.
        await S3BucketInitializer.EnsureBucketExistsAsync(
            scope.ServiceProvider.GetRequiredService<IAmazonS3>(),
            scope.ServiceProvider.GetRequiredService<IOptions<AwsS3Options>>());

        // §3's 5 catalog products - idempotent, same pattern as RoleSeeder.
        await WealthBank.Infrastructure.Applications.ProductSeeder.SeedAsync(scope.ServiceProvider);
    }

    // Must be one of the first things in the pipeline so it can catch
    // exceptions thrown by anything after it.
    app.UseExceptionHandler();

    // As early as possible: reject anything that didn't come through our
    // own CloudFront/Cloudflare front door before spending any more work on it.
    app.UseMiddleware<WealthBank.Api.Middleware.OriginVerifyMiddleware>();

    // Must come before UseAuthentication/UseAuthorization: the CORS headers
    // need to be on the response even for the preflight OPTIONS request,
    // which never reaches auth.
    app.UseCors("Frontend");

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.MapScalarApiReference(); // interactive docs at /scalar
    }

    // Structured request logging: one log line per request (method, path,
    // status code, duration) - the .NET equivalent of `morgan`.
    app.UseSerilogRequestLogging();

    // No HTTPS redirect locally: plain http://localhost is fine for dev.
    // In AWS, CloudFront is the HTTPS boundary (see explain/02) - the app
    // itself never needs to handle TLS.
    // UseAuthentication must come before UseAuthorization: it's the step
    // that actually reads the Authorization header and populates
    // HttpContext.User from the JWT, which UseAuthorization then checks
    // against [Authorize] attributes.
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseMiddleware<MustChangePasswordMiddleware>();

    // After UseAuthorization so the "ai"/"upload" policies' per-user
    // partition key can read HttpContext.User - it's only populated once
    // authentication has run.
    app.UseRateLimiter();

    app.MapControllers();
    app.MapHub<WealthBank.Infrastructure.Notifications.NotificationsHub>("/hubs/notifications");

    // Liveness: "is the process even running?" No dependency checks -
    // Predicate excludes every registered check. If this fails, the
    // container/process itself is stuck and should be restarted.
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = _ => false,
    });

    // Readiness: "can this instance actually serve traffic right now?"
    // Predicate includes every registered check - currently just the Postgres
    // check registered in AddInfrastructure(), so this endpoint now genuinely
    // fails if the database is unreachable, even though the process (/live)
    // is still running fine. The load balancer calls this before routing
    // requests to an instance.
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = _ => true,
    });

    Log.Information("Starting WealthBank API");
    app.Run();
}
catch (Exception ex) when (ex is not Microsoft.Extensions.Hosting.HostAbortedException)
{
    // HostAbortedException is deliberately thrown by `dotnet ef` tooling - it
    // builds the host just far enough to discover AppDbContext, then aborts
    // on purpose. That's expected during `migrations add`/`database update`,
    // not a real crash, so it's excluded here to avoid a misleading Fatal log.
    Log.Fatal(ex, "WealthBank API terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

// Top-level statements compile to an internal `Program` class by default,
// invisible outside this assembly. This explicit partial declaration makes
// it public so WealthBank.Api.IntegrationTests can boot the whole app
// in-memory via WebApplicationFactory<Program> - the .NET equivalent of
// `require('../app')` in an Express supertest file instead of hitting a
// real running server over HTTP.
public partial class Program;
