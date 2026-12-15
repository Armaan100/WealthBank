namespace WealthBank.Domain.Entities;

/// <summary>§3/DOC-01: per-application documents that prove eligibility for ONE product - distinct from KYC's once-per-customer identity documents (KycDocumentType).</summary>
public enum ProductDocumentType
{
    IncomeProof,
    BankStatement,
}
