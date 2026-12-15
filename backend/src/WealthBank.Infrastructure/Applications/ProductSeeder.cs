using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Applications;

/// <summary>
/// Seeds §3's 5 catalog products on startup - idempotent (checks existing
/// Codes first), the same "safe to run on every boot" pattern as RoleSeeder.
/// A real Admin-managed catalog (ADM-04) would let staff edit this through a
/// screen instead; that's a Could-priority item, deferred.
/// </summary>
public static class ProductSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var dbContext = services.GetRequiredService<AppDbContext>();
        var existingCodes = await dbContext.Products.Select(p => p.Code).ToListAsync();

        var seedProducts = new List<Product>
        {
            Product.Seed(
                "SAV", "Savings Account", ProductCategory.Deposit,
                "A simple, no-frills savings account for everyday banking.",
                ["No minimum balance", "Free debit card", "Online & mobile banking"],
                minAge: 18, maxAge: null, minAnnualIncome: null, requiresEmployment: false,
                requiredProductDocuments: []),
            Product.Seed(
                "FD", "Fixed Deposit", ProductCategory.Deposit,
                "Lock in a fixed rate of return for a term you choose.",
                ["Tenure from 6 to 120 months", "Guaranteed returns", "Auto-renewal option"],
                minAge: 18, maxAge: null, minAnnualIncome: null, requiresEmployment: false,
                requiredProductDocuments: []),
            Product.Seed(
                "CC", "Credit Card", ProductCategory.Credit,
                "A revolving credit line with rewards on everyday spending.",
                ["Reward points on every purchase", "Airport lounge access", "Zero-liability fraud protection"],
                minAge: 21, maxAge: 65, minAnnualIncome: 300_000m, requiresEmployment: false,
                requiredProductDocuments: [ProductDocumentType.IncomeProof]),
            Product.Seed(
                "PL", "Personal Loan", ProductCategory.Credit,
                "An unsecured loan for any personal expense, with flexible tenure.",
                ["No collateral required", "Flexible tenure", "Competitive interest rates"],
                minAge: 21, maxAge: 60, minAnnualIncome: 250_000m, requiresEmployment: true,
                requiredProductDocuments: [ProductDocumentType.IncomeProof, ProductDocumentType.BankStatement]),
            Product.Seed(
                "WM", "Wealth Advisory / Portfolio Account", ProductCategory.Investment,
                "A managed investment portfolio built around your risk appetite and goals.",
                ["Dedicated advisory", "Diversified portfolio options", "Regular performance reviews"],
                minAge: 18, maxAge: null, minAnnualIncome: null, requiresEmployment: false,
                requiredProductDocuments: []),
        };

        foreach (var product in seedProducts)
        {
            if (!existingCodes.Contains(product.Code))
            {
                dbContext.Products.Add(product);
            }
        }

        await dbContext.SaveChangesAsync();
    }
}
