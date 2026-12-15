namespace WealthBank.Application.Features.Profile;

/// <summary>PROF-02. The wire/DTO shape - WealthBank.Domain.Entities.Address is the persisted shape; kept separate so Domain stays free of any serialization concern.</summary>
public sealed record AddressDto(string Street, string City, string State, string PostalCode, string Country);
