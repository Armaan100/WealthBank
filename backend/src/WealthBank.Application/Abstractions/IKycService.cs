using WealthBank.Domain.Entities;

namespace WealthBank.Application.Abstractions;

/// <summary>KYC-01..08.</summary>
public interface IKycService
{
    /// <summary>Used both for a customer viewing their own status and an officer reviewing a specific customer - same data, the API layer decides what to redact for which audience.</summary>
    Task<KycStatusResult> GetStatusAsync(Guid customerUserId, CancellationToken cancellationToken);

    Task<UploadDocumentOutcome> UploadDocumentAsync(
        Guid customerUserId,
        KycDocumentType documentType,
        Stream content,
        string contentType,
        long sizeBytes,
        CancellationToken cancellationToken);

    /// <summary>FILE-03: the authorization check (owner, or an officer) happens here, before any URL is ever issued.</summary>
    Task<DownloadUrlResult> GetDocumentDownloadUrlAsync(
        Guid requestingUserId, bool requesterIsOfficer, Guid documentId, CancellationToken cancellationToken);

    /// <summary>KYC-07: the officer queue - every customer whose KYC needs an officer's attention. callerUserId is only used to resolve "do I already have a pending request" for an Officer caller - harmless for an Admin/SubAdmin caller, who never has one.</summary>
    Task<IReadOnlyList<KycQueueEntry>> GetQueueAsync(Guid callerUserId, CancellationToken cancellationToken);

    /// <summary>Verify/reject both require <see cref="CustomerProfile.AssignedKycOfficerUserId"/> to equal officerUserId - enforced here uniformly for every role, Admin included (see KycService.VerifyDocumentAsync's doc comment for why there's deliberately no Admin bypass).</summary>
    Task<DocumentDecisionOutcome> VerifyDocumentAsync(Guid officerUserId, Guid documentId, CancellationToken cancellationToken);

    Task<DocumentDecisionOutcome> RejectDocumentAsync(
        Guid officerUserId,
        Guid documentId,
        DocumentRejectionReasonCode reasonCode,
        string? comment,
        CancellationToken cancellationToken);

    /// <summary>Who an Admin/SubAdmin is allowed to push a case to directly - Main Admin sees every Officer and SubAdmin; a SubAdmin sees only the Officers it personally created.</summary>
    Task<IReadOnlyList<AssignableStaffEntry>> GetAssignableStaffAsync(Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken);

    /// <summary>The "push" path: an Admin/SubAdmin directly assigns (or re-assigns) a case, including to themself.</summary>
    Task<KycActionOutcome> AssignAsync(
        Guid actorUserId, bool isMainAdmin, Guid customerUserId, Guid assigneeUserId, CancellationToken cancellationToken);

    /// <summary>The "pull" path: an Officer asks for access to one specific open-pool case - routed to whoever created them.</summary>
    Task<KycActionOutcome> RequestAccessAsync(Guid officerUserId, Guid customerUserId, CancellationToken cancellationToken);

    /// <summary>Every access request ever routed to this Admin/SubAdmin (pending and decided), newest first.</summary>
    Task<IReadOnlyList<KycAccessRequestDto>> GetAccessRequestsAsync(Guid callerUserId, CancellationToken cancellationToken);

    /// <summary>Approving assigns the case to the requesting Officer; approving a request for a case someone else already grabbed in the meantime auto-declines it instead, with a clear reason.</summary>
    Task<KycActionOutcome> DecideAccessRequestAsync(
        Guid deciderUserId, Guid requestId, bool approve, string? note, CancellationToken cancellationToken);
}

/// <summary>KYC-02/KYC-08's customer-level state machine, derived from the 4 documents' individual statuses - never stored directly (see CustomerProfile.AddressReverificationRequired's doc comment).</summary>
public enum KycOverallStatus
{
    NotStarted,
    Submitted,
    Verified,
    Rejected,
    ReverificationRequired,
}

public sealed record KycDocumentStatus(
    KycDocumentType DocumentType,
    Guid? DocumentId,
    DocumentStatus? Status,
    DocumentRejectionReasonCode? RejectionReasonCode,
    string? CustomerFacingRejectionReason,
    DateTime? UploadedAtUtc);

public sealed record KycStatusResult(
    Guid CustomerUserId,
    string FullName,
    string Email,
    KycOverallStatus OverallStatus,
    IReadOnlyList<KycDocumentStatus> Documents,
    Guid? AssignedToUserId,
    string? AssignedToName);

public sealed record UploadDocumentOutcome(bool Succeeded, IReadOnlyList<string> Errors, Guid? DocumentId)
{
    public static UploadDocumentOutcome Success(Guid documentId) => new(true, [], documentId);

    public static UploadDocumentOutcome Failure(string error) => new(false, [error], null);
}

public sealed record DownloadUrlResult(bool Succeeded, string? Url, string? Error)
{
    public static DownloadUrlResult Success(string url) => new(true, url, null);

    public static DownloadUrlResult Failure(string error) => new(false, null, error);
}

public sealed record DocumentDecisionOutcome(bool Succeeded, string? Error, int StatusCode = 404)
{
    public static readonly DocumentDecisionOutcome Success = new(true, null);

    public static DocumentDecisionOutcome Failure(string error, int statusCode = 404) => new(false, error, statusCode);
}

public sealed record KycQueueEntry(
    Guid CustomerUserId,
    string FullName,
    string Email,
    KycOverallStatus OverallStatus,
    DateTime OldestPendingAtUtc,
    Guid? AssignedToUserId,
    string? AssignedToName,
    bool HasMyPendingRequest);

public sealed record AssignableStaffEntry(Guid UserId, string FullName, string Email, string Role);

public sealed record KycAccessRequestDto(
    Guid Id,
    Guid CustomerUserId,
    string CustomerFullName,
    Guid RequestedByOfficerUserId,
    string RequestedByOfficerName,
    string Status,
    DateTime RequestedAtUtc,
    DateTime? DecidedAtUtc,
    string? DecisionNote);

public sealed record KycActionOutcome(bool Succeeded, string? Error, int StatusCode = 400)
{
    public static readonly KycActionOutcome Success = new(true, null);

    public static KycActionOutcome Failure(string error, int statusCode = 400) => new(false, error, statusCode);
}
