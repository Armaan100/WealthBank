using WealthBank.Application.Abstractions;

namespace WealthBank.Application.Features.Applications;

/// <summary>
/// §3's "Extra fields captured" column, as wizard field metadata. Kept as a
/// small static lookup here (not a generic dynamic-forms schema engine) -
/// there are exactly 5 seed products and their extra fields don't change
/// per-customer, so a switch is the honest amount of flexibility this needs.
/// A real Admin-managed catalog (ADM-04) is a Could-priority item, deferred.
/// </summary>
public static class ProductFieldCatalog
{
    public static IReadOnlyList<ProductFieldDescriptor> FieldsFor(string productCode) =>
        productCode.ToUpperInvariant() switch
        {
            "SAV" => [new("initialDepositAmount", "Initial deposit amount", "decimal", true)],
            "FD" =>
            [
                new("amount", "Amount", "decimal", true),
                new("tenureMonths", "Tenure (months)", "int", true),
            ],
            "CC" =>
            [
                new("cardVariant", "Card variant", "string", true),
                new("requestedLimit", "Requested limit", "decimal", true),
            ],
            "PL" =>
            [
                new("amount", "Amount", "decimal", true),
                new("tenureMonths", "Tenure (months)", "int", true),
                new("purpose", "Purpose", "string", true),
            ],
            "WM" =>
            [
                new("investmentAmount", "Investment amount", "decimal", true),
                new("riskAppetite", "Risk appetite", "string", true),
                new("horizonYears", "Investment horizon (years)", "int", true),
            ],
            _ => [],
        };

    /// <summary>
    /// Checked at Submit (not just "is it present"): FD-02's amount/tenure
    /// bounds from §3 are real business rules, not just form plumbing.
    /// Returns every problem found, not just the first, so the customer can
    /// fix the whole wizard step in one pass.
    /// </summary>
    public static IReadOnlyList<string> Validate(string productCode, IReadOnlyDictionary<string, string> fields)
    {
        var errors = new List<string>();
        var required = FieldsFor(productCode);

        foreach (var field in required)
        {
            if (!fields.TryGetValue(field.Key, out var value) || string.IsNullOrWhiteSpace(value))
            {
                errors.Add($"{field.Label} is required.");
                continue;
            }

            if (field.Type == "decimal" && !decimal.TryParse(value, out _))
            {
                errors.Add($"{field.Label} must be a number.");
            }

            if (field.Type == "int" && !int.TryParse(value, out _))
            {
                errors.Add($"{field.Label} must be a whole number.");
            }
        }

        switch (productCode.ToUpperInvariant())
        {
            case "FD":
                if (fields.TryGetValue("amount", out var fdAmount) && decimal.TryParse(fdAmount, out var fdAmountValue) && fdAmountValue < 10_000)
                {
                    errors.Add("Fixed Deposit amount must be at least 10,000.");
                }

                if (fields.TryGetValue("tenureMonths", out var fdTenure) && int.TryParse(fdTenure, out var fdTenureValue) && (fdTenureValue < 6 || fdTenureValue > 120))
                {
                    errors.Add("Fixed Deposit tenure must be between 6 and 120 months.");
                }

                break;

            case "WM":
                if (fields.TryGetValue("riskAppetite", out var risk)
                    && risk is not ("Conservative" or "Moderate" or "Aggressive"))
                {
                    errors.Add("Risk appetite must be Conservative, Moderate, or Aggressive.");
                }

                break;
        }

        return errors;
    }
}
