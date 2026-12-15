namespace WealthBank.Domain.Entities;

/// <summary>
/// BO-06: the fixed list for rejecting a whole APPLICATION - distinct from
/// DocumentRejectionReasonCode, which rejects one DOCUMENT. "This one page
/// was unreadable" and "this applicant doesn't qualify" are different kinds
/// of decision and need their own vocabulary.
/// </summary>
public enum ApplicationRejectionReasonCode
{
    EligibilityNotMet,
    IncompleteDocumentation,
    FraudSuspected,
    DuplicateApplication,
    Other,
}
