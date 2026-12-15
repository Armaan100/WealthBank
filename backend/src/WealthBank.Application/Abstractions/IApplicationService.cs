using WealthBank.Domain.Entities;

namespace WealthBank.Application.Abstractions;

/// <summary>APP-01..09, DOC-01..03.</summary>
public interface IApplicationService
{
    /// <summary>APP-01: public, no login needed.</summary>
    Task<IReadOnlyList<ProductSummary>> GetCatalogAsync(CancellationToken cancellationToken);

    /// <summary>APP-01: public, no login needed.</summary>
    Task<ProductDetailResult?> GetProductDetailAsync(string productCode, CancellationToken cancellationToken);

    /// <summary>APP-02: requires login + a complete profile.</summary>
    Task<EligibilityCheckResult> CheckEligibilityAsync(Guid customerUserId, string productCode, CancellationToken cancellationToken);

    /// <summary>Starts a new Draft, or returns the customer's existing Draft for this product if one is already open (APP-04). Fails if the customer already has a non-terminal application for this product (APP-07).</summary>
    Task<StartDraftOutcome> StartOrResumeDraftAsync(Guid customerUserId, string productCode, CancellationToken cancellationToken);

    /// <summary>APP-04: autosave of the wizard's product-specific fields.</summary>
    Task<ApplicationActionOutcome> SaveDraftAsync(
        Guid customerUserId, Guid applicationId, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken);

    /// <summary>DOC-01. Only while the application is still Draft.</summary>
    Task<UploadDocumentOutcome> UploadProductDocumentAsync(
        Guid customerUserId,
        Guid applicationId,
        ProductDocumentType documentType,
        Stream content,
        string contentType,
        long sizeBytes,
        CancellationToken cancellationToken);

    /// <summary>DOC-03: only while Draft.</summary>
    Task<ApplicationActionOutcome> DeleteProductDocumentAsync(
        Guid customerUserId, Guid applicationId, Guid documentId, CancellationToken cancellationToken);

    /// <summary>FILE-03, shared with KYC's download-url pattern: authorization happens here before any URL is issued.</summary>
    Task<DownloadUrlResult> GetDocumentDownloadUrlAsync(
        Guid requestingUserId, bool requesterIsOfficer, Guid documentId, CancellationToken cancellationToken);

    /// <summary>APP-03's last step. Validates profile complete, KYC >= Submitted (KYC-04), and all mandatory product documents uploaded (DOC-02) before taking the APP-05 snapshot and assigning the APP-06 reference number.</summary>
    Task<ApplicationActionOutcome> SubmitApplicationAsync(Guid customerUserId, Guid applicationId, CancellationToken cancellationToken);

    /// <summary>APP-08.</summary>
    Task<ApplicationActionOutcome> WithdrawApplicationAsync(Guid customerUserId, Guid applicationId, CancellationToken cancellationToken);

    /// <summary>APP-09.</summary>
    Task<IReadOnlyList<ApplicationSummary>> GetMyApplicationsAsync(Guid customerUserId, CancellationToken cancellationToken);

    /// <summary>TRK-01. Works for the application's own customer, or any officer/admin (same anti-enumeration shape as KYC's download-url: "not found" covers both "doesn't exist" and "isn't yours").</summary>
    Task<ApplicationDetailResult?> GetApplicationDetailAsync(
        Guid requestingUserId, bool requesterIsOfficer, Guid applicationId, CancellationToken cancellationToken);

    /// <summary>DOC-01, re-opened: uploading is also allowed while DocumentsRequired (BO-05's whole point is letting the customer fix exactly this), not just Draft.</summary>
    Task<ApplicationActionOutcome> ResubmitAsync(Guid customerUserId, Guid applicationId, CancellationToken cancellationToken);

    /// <summary>BO-01: the officer work queue, enriched with assignment info the same way KYC's queue is.</summary>
    Task<IReadOnlyList<ApplicationQueueEntry>> GetQueueAsync(
        Guid officerUserId, ApplicationQueueFilter filter, CancellationToken cancellationToken);

    /// <summary>Who the caller is allowed to push an application to directly - same rule KYC uses (Main Admin: any Officer/SubAdmin; SubAdmin: only Officers it created).</summary>
    Task<IReadOnlyList<AssignableStaffEntry>> GetAssignableStaffAsync(Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken);

    /// <summary>
    /// The "push" path, replacing BO-02's old open self-pickup: an Admin/SubAdmin assigns (or re-assigns) an
    /// application directly, including to themself. Fails with "KYC verification not completed" if the
    /// customer's KYC isn't Verified yet - an application can't even be picked up for review until then.
    /// </summary>
    Task<ApplicationActionOutcome> AssignAsync(
        Guid actorUserId, bool isMainAdmin, Guid applicationId, Guid assigneeUserId, CancellationToken cancellationToken);

    /// <summary>The "pull" path: an Officer asks to be assigned one specific open-pool application - routed to whoever created them. Same KYC-Verified gate as AssignAsync.</summary>
    Task<ApplicationActionOutcome> RequestAccessAsync(Guid officerUserId, Guid applicationId, CancellationToken cancellationToken);

    /// <summary>Every access request ever routed to the caller (pending and decided), newest first - visible only to Admin/SubAdmin.</summary>
    Task<IReadOnlyList<ApplicationAccessRequestDto>> GetAccessRequestsAsync(Guid callerUserId, CancellationToken cancellationToken);

    Task<ApplicationActionOutcome> DecideAccessRequestAsync(
        Guid deciderUserId, Guid requestId, bool approve, string? note, CancellationToken cancellationToken);

    /// <summary>BO-04, scoped to a product document (the KYC equivalent already exists on IKycService). No Admin bypass, same as KYC: only the officer this application is currently assigned to can act on it.</summary>
    Task<DocumentDecisionOutcome> VerifyProductDocumentAsync(Guid officerUserId, Guid documentId, CancellationToken cancellationToken);

    /// <summary>BO-04.</summary>
    Task<DocumentDecisionOutcome> RejectProductDocumentAsync(
        Guid officerUserId, Guid documentId, DocumentRejectionReasonCode reasonCode, string? comment, CancellationToken cancellationToken);

    /// <summary>BO-05.</summary>
    Task<ApplicationActionOutcome> RequestDocumentsAsync(
        Guid officerUserId, Guid applicationId, string customerVisibleComment, CancellationToken cancellationToken);

    /// <summary>BO-06. Requires customer KYC Verified and every product document Verified.</summary>
    Task<ApplicationActionOutcome> ApproveApplicationAsync(Guid officerUserId, Guid applicationId, CancellationToken cancellationToken);

    /// <summary>BO-06.</summary>
    Task<ApplicationActionOutcome> RejectApplicationAsync(
        Guid officerUserId, Guid applicationId, ApplicationRejectionReasonCode reasonCode, string? internalNote, CancellationToken cancellationToken);
}

public sealed record ProductFieldDescriptor(string Key, string Label, string Type, bool Required);

public sealed record ProductSummary(
    string Code,
    string Name,
    string Category,
    string Description,
    IReadOnlyList<string> Features,
    IReadOnlyList<string> RequiredProductDocuments);

public sealed record ProductDetailResult(
    string Code,
    string Name,
    string Category,
    string Description,
    IReadOnlyList<string> Features,
    IReadOnlyList<string> RequiredProductDocuments,
    int MinAge,
    int? MaxAge,
    decimal? MinAnnualIncome,
    bool RequiresEmployment,
    IReadOnlyList<ProductFieldDescriptor> Fields);

public sealed record EligibilityCheckResult(bool Eligible, IReadOnlyList<string> Reasons);

public sealed record StartDraftOutcome(bool Succeeded, string? Error, int StatusCode, Guid? ApplicationId)
{
    public static StartDraftOutcome Success(Guid applicationId) => new(true, null, StatusCodesSuccess, applicationId);

    public static StartDraftOutcome Failure(string error, int statusCode) => new(false, error, statusCode, null);

    private const int StatusCodesSuccess = 200;
}

public sealed record ApplicationActionOutcome(bool Succeeded, string? Error, int StatusCode)
{
    public static readonly ApplicationActionOutcome Success = new(true, null, 200);

    public static ApplicationActionOutcome Failure(string error, int statusCode) => new(false, error, statusCode);
}

public sealed record ApplicationDocumentStatusDto(
    ProductDocumentType DocumentType,
    Guid? DocumentId,
    DocumentStatus? Status,
    DocumentRejectionReasonCode? RejectionReasonCode,
    string? CustomerFacingRejectionReason,
    DateTime? UploadedAtUtc);

public sealed record ApplicationHistoryEntryDto(
    ApplicationStatus? FromStatus,
    ApplicationStatus ToStatus,
    DateTime TimestampUtc,
    string? CustomerVisibleComment,
    string? InternalNote);

public sealed record ApplicationSummary(
    Guid Id,
    string? ReferenceNumber,
    string ProductCode,
    string ProductName,
    ApplicationStatus Status,
    DateTime UpdatedAtUtc,
    string NextAction);

public sealed record ApplicationDetailResult(
    Guid Id,
    string? ReferenceNumber,
    Guid CustomerUserId,
    string CustomerFullName,
    string CustomerEmail,
    string ProductCode,
    string ProductName,
    ApplicationStatus Status,
    Guid? AssignedOfficerUserId,
    string? AssignedOfficerName,
    ApplicationRejectionReasonCode? RejectionReasonCode,
    IReadOnlyDictionary<string, string> ExtraFields,
    IReadOnlyDictionary<string, object?>? ProfileSnapshot,
    IReadOnlyList<ApplicationDocumentStatusDto> Documents,
    IReadOnlyList<ApplicationHistoryEntryDto> History,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? SubmittedAtUtc);

public sealed record ApplicationQueueFilter(ApplicationStatus? Status, string? ProductCode, bool AssignedToMeOnly);

public sealed record ApplicationQueueEntry(
    Guid Id,
    string? ReferenceNumber,
    string ProductCode,
    string ProductName,
    ApplicationStatus Status,
    Guid CustomerUserId,
    string CustomerFullName,
    Guid? AssignedOfficerUserId,
    string? AssignedOfficerName,
    bool HasMyPendingRequest,
    bool KycVerified,
    DateTime WaitingSinceUtc,
    double WaitingHours,
    bool IsOverSla);

public sealed record ApplicationAccessRequestDto(
    Guid Id,
    Guid ApplicationId,
    string? ApplicationReferenceNumber,
    Guid CustomerUserId,
    string CustomerFullName,
    Guid RequestedByOfficerUserId,
    string RequestedByOfficerName,
    string Status,
    DateTime RequestedAtUtc,
    DateTime? DecidedAtUtc,
    string? DecisionNote);
