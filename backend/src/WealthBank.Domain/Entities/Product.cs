namespace WealthBank.Domain.Entities;

/// <summary>
/// §3's product catalog. Data-driven (lives in the database, not a C#
/// enum/switch), but the actual seed values still originate in code
/// (ProductSeeder, run idempotently at startup, the same pattern as
/// RoleSeeder) - a real Admin-managed catalog screen is ADM-04, a Could-
/// priority item deferred along with the rest of Admin/back-office.
/// </summary>
public sealed class Product
{
    public Guid Id { get; private set; }

    /// <summary>The short seed code (e.g. "CC") - what Applications link to, and what's in a reference number's context.</summary>
    public string Code { get; private set; }

    public string Name { get; private set; }

    public ProductCategory Category { get; private set; }

    public string Description { get; private set; }

    /// <summary>Short marketing bullet points - public, shown on the catalog page (APP-01).</summary>
    public List<string> Features { get; private set; }

    public int MinAge { get; private set; }

    public int? MaxAge { get; private set; }

    public decimal? MinAnnualIncome { get; private set; }

    public bool RequiresEmployment { get; private set; }

    /// <summary>The per-application product documents required for THIS product (DOC-01/DOC-02) - empty for products where KYC alone is enough.</summary>
    public List<ProductDocumentType> RequiredProductDocuments { get; private set; }

    public bool IsActive { get; private set; }

    private Product()
    {
        Code = string.Empty;
        Name = string.Empty;
        Description = string.Empty;
        Features = [];
        RequiredProductDocuments = [];
    }

    private Product(
        Guid id,
        string code,
        string name,
        ProductCategory category,
        string description,
        List<string> features,
        int minAge,
        int? maxAge,
        decimal? minAnnualIncome,
        bool requiresEmployment,
        List<ProductDocumentType> requiredProductDocuments)
    {
        Id = id;
        Code = code;
        Name = name;
        Category = category;
        Description = description;
        Features = features;
        MinAge = minAge;
        MaxAge = maxAge;
        MinAnnualIncome = minAnnualIncome;
        RequiresEmployment = requiresEmployment;
        RequiredProductDocuments = requiredProductDocuments;
        IsActive = true;
    }

    public static Product Seed(
        string code,
        string name,
        ProductCategory category,
        string description,
        List<string> features,
        int minAge,
        int? maxAge,
        decimal? minAnnualIncome,
        bool requiresEmployment,
        List<ProductDocumentType> requiredProductDocuments)
    {
        return new Product(
            Guid.NewGuid(), code, name, category, description, features,
            minAge, maxAge, minAnnualIncome, requiresEmployment, requiredProductDocuments);
    }
}
