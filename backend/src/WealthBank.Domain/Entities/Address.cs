namespace WealthBank.Domain.Entities;

/// <summary>
/// A postal address. A value object (no identity of its own, compared by
/// value) - EF Core maps it as an owned type, living in CustomerProfile's own
/// table (as current_street, current_city, ... / permanent_street, ...)
/// rather than a separate table with a foreign key.
/// </summary>
public sealed record Address(string Street, string City, string State, string PostalCode, string Country);
