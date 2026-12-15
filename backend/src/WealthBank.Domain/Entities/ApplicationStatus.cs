namespace WealthBank.Domain.Entities;

/// <summary>§5.1's application lifecycle state machine.</summary>
public enum ApplicationStatus
{
    Draft,
    Submitted,
    UnderReview,
    DocumentsRequired,
    Approved,
    Rejected,
    Withdrawn,
    Expired,
}
