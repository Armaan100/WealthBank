namespace WealthBank.Domain.Entities;

/// <summary>KYC-01: the four documents required to verify a customer, once, reused for every product (KYC-05).</summary>
public enum KycDocumentType
{
    IdProof,
    AddressProof,
    Photo,
    PanCard,
}
