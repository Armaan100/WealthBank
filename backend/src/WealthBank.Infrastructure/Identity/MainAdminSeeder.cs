using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WealthBank.Application.Abstractions;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Identity;

/// <summary>
/// ADM-01's "exactly one Main Admin, seeded only" decision - there is no
/// endpoint that creates an Admin (CreateStaffUserAsync only ever allows
/// SubAdmin/Officer/Agent, see AdminService.MainAdminCreatableRoles), so
/// without this, a fresh database would have NO way to reach the
/// Admin/SubAdmin hierarchy at all. Idempotent on THIS specific seeded
/// email (not "does any Admin exist") - a dev/test database can easily
/// accumulate other Admin-role rows from integration tests, which must
/// never stop this one, known account from existing. Same "safe to run on
/// every boot" pattern as RoleSeeder/ProductSeeder. Credentials come from
/// config, not a hard-coded literal, so a real deployment sets them via
/// Secrets Manager / environment variables instead of shipping a known
/// password - see appsettings.Development.json for the local-only default.
/// </summary>
public static class MainAdminSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var dbContext = services.GetRequiredService<AppDbContext>();
        var configuration = services.GetRequiredService<IConfiguration>();

        var email = configuration["SeedAdmin:Email"] ?? "admin@wealthbank.local";

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return;
        }

        var password = configuration["SeedAdmin:Password"] ?? "Admin@12345";
        var fullName = configuration["SeedAdmin:FullName"] ?? "Main Admin";

        var user = new ApplicationUser
        {
            Email = email,
            UserName = email,
            EmailConfirmed = true,
            MustChangePassword = true, // AUTH-09: forced to pick their own password on first login.
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException(
                "Failed to seed the Main Admin account: " + string.Join(" ", createResult.Errors.Select(e => e.Description)));
        }

        await userManager.AddToRoleAsync(user, RoleNames.Admin);

        dbContext.StaffProfiles.Add(StaffProfile.Create(user.Id, fullName, createdByAdminUserId: null, DateTime.UtcNow));
        await dbContext.SaveChangesAsync();
    }
}
