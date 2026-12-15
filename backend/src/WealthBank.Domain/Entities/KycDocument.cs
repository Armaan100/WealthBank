namespace WealthBank.Domain.Entities;

/// <summary>
/// One uploaded KYC document (KYC-01, FILE-01..05). FILE-04: rejected
/// documents are re-uploaded as a NEW row, not overwritten - history is
/// kept. <see cref="IsCurrent"/> marks which row is the active one for its
/// (CustomerUserId, DocumentType) pair; older rows stay for audit only.
/// </summary>
public sealed class KycDocument
{
    public Guid Id { get; private set; }

    public Guid CustomerUserId { get; private set; }

    public KycDocumentType DocumentType { get; private set; }

    /// <summary>
    /// The server-generated object key in file storage (FILE-02: never the
    /// user's own filename - see IFileStorage.BuildKey). Infrastructure's
    /// problem to interpret, Domain just remembers which key is "this
    /// document".
    /// </summary>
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

    private KycDocument()
    {
        StorageKey = string.Empty;
        ContentType = string.Empty;
    }

    private KycDocument(
        Guid id,
        Guid customerUserId,
        KycDocumentType documentType,
        string storageKey,
        string contentType,
        long sizeBytes,
        DateTime uploadedAtUtc)
    {
        Id = id;
        CustomerUserId = customerUserId;
        DocumentType = documentType;
        StorageKey = storageKey;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        Status = DocumentStatus.Uploaded;
        IsCurrent = true;
        UploadedAtUtc = uploadedAtUtc;
    }

    public static KycDocument Upload(
        Guid customerUserId,
        KycDocumentType documentType,
        string storageKey,
        string contentType,
        long sizeBytes,
        DateTime nowUtc)
    {
        return new KycDocument(
            Guid.NewGuid(), customerUserId, documentType, storageKey, contentType, sizeBytes, nowUtc);
    }

    /// <summary>The previous "current" document for this slot, once a re-upload replaces it - kept, just no longer active.</summary>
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

    /// <summary>
    /// KYC-06/TRK-04: what the CUSTOMER sees. SUSPECTED_TAMPERING is
    /// deliberately not revealed by name - §4.4.4 of the requirements:
    /// showing a fraudster exactly what was detected only teaches them how
    /// to get past it next time. Every other reason is shown plainly - they
    /// describe an honest mistake, not an attack.
    /// </summary>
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
