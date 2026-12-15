namespace WealthBank.Domain.Entities;

/// <summary>
/// FILE-05's fixed list, verbatim from docs/01-business-requirements.md
/// §4.4.4 - a rejection must use one of these, never free text alone.
/// SUSPECTED_TAMPERING additionally gets a neutral customer-facing message
/// instead of its real name (see KycDocument.CustomerFacingRejectionReason) -
/// a fraudster is never told what tipped the officer off.
/// </summary>
public enum DocumentRejectionReasonCode
{
    Unreadable,
    Incomplete,
    Expired,
    Outdated,
    NameMismatch,
    DobMismatch,
    AddressMismatch,
    PhotoMismatch,
    WrongDocumentType,
    SuspectedTampering,
    IncomeMismatch,
    Other,
}
