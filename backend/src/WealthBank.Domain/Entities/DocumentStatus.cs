namespace WealthBank.Domain.Entities;

/// <summary>FILE-04. Shared by KYC documents and (later) product documents - the same lifecycle applies to both.</summary>
public enum DocumentStatus
{
    Uploaded,
    Verified,
    Rejected,
}
