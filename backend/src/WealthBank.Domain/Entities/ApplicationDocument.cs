namespace WealthBank.Domain.Entities;

/// <summary>
/// DOC-01..03. A per-application product document (Income proof, Bank
/// statement) - the application-scoped counterpart to KycDocument, sharing
/// the same upload/verify/reject mechanics and even the same DocumentStatus/
/// DocumentRejectionReasonCode (FILE-01..06 is explicitly "shared" infra -
/// §4.4.3). DOC-03: unlike a KYC document, this one can be DELETED outright
/// while its application is still Draft - there's no audit requirement for
/// something the customer removed before ever submitting.
/// </summary>
public sealed class ApplicationDocument
{
    public Guid Id { get; private set; }

    public Guid ApplicationId { get; private set; }

    public ProductDocumentType DocumentType { get; private set; }

    public string StorageKey { get; private set; }

    public string ContentType { get; private set; }

    public long SizeBytes { get; private set; }

    public DocumentStatus Status { get; private set; }

    public DocumentRejectionReasonCode? RejectionReasonCode { get; private set; }

    public string? RejectionComment { get; private set; }

    public bool IsCurrent { get; private set; }

    public DateTime UploadedAtUtc { get; private set; }

    public DateTime? DecidedAtUtc { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    private ApplicationDocument()
    {
        StorageKey = string.Empty;
        ContentType = string.Empty;
    }

    private ApplicationDocument(
        Guid id,
        Guid applicationId,
        ProductDocumentType documentType,
        string storageKey,
        string contentType,
        long sizeBytes,
        DateTime uploadedAtUtc)
    {
        Id = id;
        ApplicationId = applicationId;
        DocumentType = documentType;
        StorageKey = storageKey;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Status = DocumentStatus.Uploaded;
        IsCurrent = true;
        UploadedAtUtc = uploadedAtUtc;
    }

    public static ApplicationDocument Upload(
        Guid applicationId,
        ProductDocumentType documentType,
        string storageKey,
        string contentType,
        long sizeBytes,
        DateTime nowUtc)
    {
        return new ApplicationDocument(Guid.NewGuid(), applicationId, documentType, storageKey, contentType, sizeBytes, nowUtc);
    }

    public void MarkSuperseded()
    {
        IsCurrent = false;
    }

    public void Verify(Guid officerUserId, DateTime nowUtc)
    {
        Status = DocumentStatus.Verified;
        RejectionReasonCode = null;
        RejectionComment = null;
        DecidedByUserId = officerUserId;
        DecidedAtUtc = nowUtc;
    }

    public void Reject(Guid officerUserId, DocumentRejectionReasonCode reasonCode, string? comment, DateTime nowUtc)
    {
        Status = DocumentStatus.Rejected;
        RejectionReasonCode = reasonCode;
        RejectionComment = comment;
        DecidedByUserId = officerUserId;
        DecidedAtUtc = nowUtc;
    }

    /// <summary>Same anti-fraud-tipping rule as KycDocument.GetCustomerFacingRejectionReason - kept identical on purpose, not a slightly-different copy.</summary>
    public string? GetCustomerFacingRejectionReason()
    {
        if (RejectionReasonCode is null)
        {
            return null;
        }

        if (RejectionReasonCode == DocumentRejectionReasonCode.SuspectedTampering)
        {
            return "We couldn't verify this document. Please upload an original copy.";
        }

        return RejectionReasonCode switch
        {
            DocumentRejectionReasonCode.Unreadable => "The document isn't legible.",
            DocumentRejectionReasonCode.Incomplete => "The document is incomplete - please make sure all corners are visible.",
            DocumentRejectionReasonCode.Expired => "This document has expired.",
            DocumentRejectionReasonCode.Outdated => "This document is too old - please upload a more recent one.",
            DocumentRejectionReasonCode.NameMismatch => "The name on this document doesn't match your profile.",
            DocumentRejectionReasonCode.DobMismatch => "The date of birth on this document doesn't match your profile.",
            DocumentRejectionReasonCode.AddressMismatch => "The address on this document doesn't match your profile.",
            DocumentRejectionReasonCode.PhotoMismatch => "The photo doesn't match your other documents.",
            DocumentRejectionReasonCode.WrongDocumentType => "This doesn't look like the right type of document.",
            DocumentRejectionReasonCode.IncomeMismatch => "The income shown doesn't match what you declared.",
            _ => "We couldn't verify this document. Please check it and try again.",
        };
    }
}
