using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.Identity;

/// <summary>
/// Ensures the 3 fixed roles (Customer, Officer, Admin) exist as rows in
/// AspNetRoles. AddRoles&lt;IdentityRole&lt;Guid&gt;&gt;() in DependencyInjection.cs
/// only enables role SUPPORT in Identity - it does not create any roles.
/// Without this, UserManager.AddToRoleAsync() throws "Role X does not
/// exist" the first time anyone ever registers, on a brand new database.
///
/// Called once at startup (see Program.cs), not per-request: it's
/// idempotent (checks RoleExistsAsync first) so running it on every app
/// start is harmless, the same pattern as a one-off "seed data" script you'd
/// run after `npm run migrate` in a Node project - except here it runs
/// automatically, so a fresh database is never missing roles by accident.
/// </summary>
public static class RoleSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        foreach (var roleName in RoleNames.All)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(roleName));
            }
        }
    }
}
