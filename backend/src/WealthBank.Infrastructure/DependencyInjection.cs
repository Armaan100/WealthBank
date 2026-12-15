using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WealthBank.Application.Abstractions;
using WealthBank.Infrastructure.Admin;
using WealthBank.Infrastructure.AiAssistant;
using WealthBank.Infrastructure.Clock;
using WealthBank.Infrastructure.Email;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Kyc;
using WealthBank.Infrastructure.Notifications;
using WealthBank.Infrastructure.Persistence;
using WealthBank.Infrastructure.Profiles;
using WealthBank.Infrastructure.Security;
using WealthBank.Infrastructure.Storage;

namespace WealthBank.Infrastructure;

/// <summary>
/// One entry point that registers everything this layer provides (DbContext,
/// Identity, later: S3 file storage, SES email sender, etc.) so Program.cs
/// just calls `builder.Services.AddInfrastructure(builder.Configuration)`
/// once, instead of Program.cs needing to know the details of every
/// Infrastructure dependency.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException(
                "Connection string 'ConnectionStrings:Database' is not configured. " +
                "Check appsettings.Development.json locally, or Parameter Store in AWS.");

        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(connectionString)
            // snake_case column/table names (customer_profile, gov_id_hash, ...)
            // instead of C#'s PascalCase - matches standard Postgres convention
            // and is closer to what you're used to from MySQL.
            .UseSnakeCaseNamingConvention());

        // Wired into /health/ready (see Program.cs): a request to that endpoint
        // will now actually try `SELECT 1`-style connectivity against Postgres,
        // not just report "the process is alive".
        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>(name: "postgres");

        // AddIdentityCore (not the full AddIdentity): gives us UserManager,
        // RoleManager and the password/lockout policy machinery WITHOUT the
        // cookie-based login middleware that AddIdentity wires in by
        // default - we authenticate with JWT (added in the Login feature
        // step), not cookies, so that middleware would be dead weight.
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                // AUTH-02: min 8 chars, upper, lower, digit, symbol.
                options.Password.RequiredLength = 8;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = true;

                // AUTH-05: lock out after 5 failed attempts, for 15 minutes.
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            // Gives us SignInManager.CheckPasswordSignInAsync, used for
            // login - verifies the password AND applies the lockout policy
            // above, without activating Identity's cookie-based sign-in.
            .AddSignInManager()
            // Registers the token providers that power
            // GenerateEmailConfirmationTokenAsync/ConfirmEmailAsync (AUTH-03).
            // Without this, UserManager throws "No IUserTwoFactorTokenProvider...
            // registered" the first time anything tries to generate one.
            .AddDefaultTokenProviders();

        // AUTH-03: email confirmation tokens expire after 30 minutes -
        // DataProtectorTokenProvider is Identity's DEFAULT token provider
        // (the one AddDefaultTokenProviders() just registered), used for
        // both email confirmation and password reset tokens.
        services.Configure<DataProtectionTokenProviderOptions>(options =>
            options.TokenLifespan = TimeSpan.FromMinutes(30));

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(
                o => Encoding.UTF8.GetByteCount(o.SigningKey) >= 32,
                "Jwt:SigningKey must be at least 32 bytes (256 bits) - a weak key is crackable by brute force.")
            .ValidateOnStart();
        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();

        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.AddScoped<IEmailSender, SmtpEmailSender>();

        services.Configure<FrontendOptions>(configuration.GetSection(FrontendOptions.SectionName));

        services.Configure<SecurityOptions>(configuration.GetSection(SecurityOptions.SectionName));
        services.AddScoped<IGovIdProtector, DataProtectionGovIdProtector>();
        services.AddScoped<IProfileService, ProfileService>();

        services.Configure<AwsS3Options>(configuration.GetSection(AwsS3Options.SectionName));
        services.AddSingleton<IAmazonS3>(sp =>
        {
            var s3Options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AwsS3Options>>().Value;
            var config = new AmazonS3Config { ForcePathStyle = s3Options.ForcePathStyle };

            if (!string.IsNullOrEmpty(s3Options.ServiceUrl))
            {
                // LocalStack: a real endpoint URL instead of resolving one
                // from the region, and credentials that just need to be
                // present (LocalStack doesn't check them) - never read
                // from real AWS secrets. UseHttp must be set explicitly -
                // without it the SDK builds presigned URLs with
                // "https://localhost:4566", which LocalStack doesn't speak
                // (it's plain HTTP), even though ServiceURL itself is correct.
                config.ServiceURL = s3Options.ServiceUrl;
                config.UseHttp = s3Options.ServiceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
                config.AuthenticationRegion = s3Options.Region;
                return new AmazonS3Client(new BasicAWSCredentials("localstack", "localstack"), config);
            }

            // Real AWS: resolve the region from config and let the SDK's
            // default credential chain find the EC2 instance's IAM role -
            // never hard-coded keys in appsettings for production.
            config.RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(s3Options.Region);
            return new AmazonS3Client(config);
        });
        services.AddScoped<IFileStorage, S3FileStorage>();
        services.AddScoped<IMalwareScanner, NoOpMalwareScanner>();
        services.AddScoped<IKycService, KycService>();
        services.AddScoped<IApplicationService, Applications.ApplicationService>();
        services.AddScoped<ITicketService, Tickets.TicketService>();
        services.AddScoped<ICustomerDirectoryService, Customers.CustomerDirectoryService>();

        services.AddScoped<IIdentityService, IdentityService>();
        services.AddSingleton<IClock, SystemClock>();

        // NOTIF-01..05. SignalR itself (AddSignalR) is registered here for
        // consistency with everything else in this method; MapHub<...>()
        // still has to happen in Program.cs, after the app is built.
        services.AddSignalR();
        services.AddSingleton<EmailQueue>();
        services.AddSingleton<IEmailQueue>(sp => sp.GetRequiredService<EmailQueue>());
        services.AddScoped<INotificationService, NotificationService>();
        services.AddHostedService<EmailDispatcherBackgroundService>();
        services.AddHostedService<ApplicationNotificationScanner>();

        // ADM-01..03.
        services.AddHttpContextAccessor();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<IAdminService, AdminService>();

        // AI-01..08. ILlmClient is the one seam the provider sits behind -
        // see explain/03-ai-assistant-bedrock-design.md for the Bedrock-
        // shaped alternative this swaps in for.
        services.Configure<OpenRouterOptions>(configuration.GetSection(OpenRouterOptions.SectionName));
        services.AddHttpClient<ILlmClient, OpenRouterLlmClient>();
        services.AddScoped<IPiiRedactor, RegexPiiRedactor>();
        services.AddScoped<ContextBuilder>();
        services.AddScoped<IAiAssistantService, AiAssistantService>();

        return services;
    }
}
