using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Kyc;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Kyc;

public sealed class KycService(
    UserManager<ApplicationUser> userManager,
    AppDbContext dbContext,
    IFileStorage fileStorage,
    IMalwareScanner malwareScanner,
    INotificationService notificationService,
    IAuditLogger auditLogger,
    IClock clock,
    ILogger<KycService> logger) : IKycService
{
    public async Task<KycStatusResult> GetStatusAsync(Guid customerUserId, CancellationToken cancellationToken)
    {
        var user = await GetUserOrThrowAsync(customerUserId);
        var profile = await GetProfileOrThrowAsync(customerUserId, cancellationToken);
        var currentDocuments = await dbContext.KycDocuments
            .Where(d => d.CustomerUserId == customerUserId && d.IsCurrent)
            .ToListAsync(cancellationToken);

        var documentStatuses = ToDocumentStatuses(currentDocuments);
        var overall = ComputeOverallStatus(documentStatuses, profile.AddressReverificationRequired);
        var assignedToName = await ResolveDisplayNameAsync(profile.AssignedKycOfficerUserId);

        return new KycStatusResult(
            customerUserId, profile.FullName, user.Email!, overall, documentStatuses,
            profile.AssignedKycOfficerUserId, assignedToName);
    }

    public async Task<UploadDocumentOutcome> UploadDocumentAsync(
        Guid customerUserId,
        KycDocumentType documentType,
        Stream content,
        string contentType,
        long sizeBytes,
        CancellationToken cancellationToken)
    {
        // KYC-03: the officer compares documents against profile data, so
        // there must be complete profile data to compare against before
        // any document is even accepted.
        var profile = await GetProfileOrThrowAsync(customerUserId, cancellationToken);
        if (!profile.IsComplete)
        {
            return UploadDocumentOutcome.Failure("Complete your profile before submitting KYC documents.");
        }

        // BR-10: 3 versions per document type per customer, counting every
        // version ever uploaded (current + superseded), not just the live one.
        var existingVersionCount = await dbContext.KycDocuments
            .CountAsync(d => d.CustomerUserId == customerUserId && d.DocumentType == documentType, cancellationToken);
        if (existingVersionCount >= 3)
        {
            return UploadDocumentOutcome.Failure(
                "You've reached the re-upload limit for this document. Please raise a support ticket for help.");
        }

        if (sizeBytes > FileSignatureValidator.MaxSizeBytes)
        {
            return UploadDocumentOutcome.Failure("File is too large. Maximum size is 5 MB.");
        }

        // Buffered in memory (capped at 5MB above) because the content needs
        // to be inspected TWICE - once for its magic bytes, once for the
        // malware scan - and then uploaded; a plain forward-only request
        // stream can't be rewound for that.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;

        var header = new byte[8];
        var bytesRead = await buffer.ReadAsync(header, cancellationToken);
        buffer.Position = 0;

        if (bytesRead < header.Length || !FileSignatureValidator.IsAllowedFileType(header))
        {
            return UploadDocumentOutcome.Failure("Unsupported file type. Allowed formats: PDF, JPG, PNG.");
        }

        var isClean = await malwareScanner.IsCleanAsync(buffer, cancellationToken);
        buffer.Position = 0;
        if (!isClean)
        {
            logger.LogWarning("Rejected KYC document upload for user {UserId}: failed malware scan.", customerUserId);
            return UploadDocumentOutcome.Failure("This file could not be accepted. Please try a different file.");
        }

        // §7's "KYC submitted" (and "New KYC submission in queue") only
        // fires the first time this upload actually completes the overall
        // Submitted state - captured before anything changes below.
        var documentsBeforeUpload = await dbContext.KycDocuments
            .Where(d => d.CustomerUserId == customerUserId && d.IsCurrent)
            .ToListAsync(cancellationToken);
        var overallBeforeUpload = ComputeOverallStatus(ToDocumentStatuses(documentsBeforeUpload), profile.AddressReverificationRequired);

        var now = clock.UtcNow;
        // Captured before uploading: PutObjectRequest.AutoCloseStream
        // defaults to true, so the S3 client disposes `buffer` once the
        // upload completes - reading buffer.Length afterward would throw.
        var contentLength = buffer.Length;
        var storageKey = $"kyc/{customerUserId}/{documentType}/{Guid.NewGuid()}.{ExtensionFor(header)}";
        await fileStorage.UploadAsync(storageKey, buffer, contentType, cancellationToken);

        // FILE-04: the old document for this slot is superseded, not
        // deleted - its row (and rejection history, if any) stays for audit.
        foreach (var old in documentsBeforeUpload.Where(d => d.DocumentType == documentType))
        {
            old.MarkSuperseded();
        }

        var document = KycDocument.Upload(customerUserId, documentType, storageKey, contentType, contentLength, now);
        dbContext.KycDocuments.Add(document);
        await dbContext.SaveChangesAsync(cancellationToken);

        var documentsAfterUpload = documentsBeforeUpload.Where(d => d.DocumentType != documentType).Append(document).ToList();
        var overallAfterUpload = ComputeOverallStatus(ToDocumentStatuses(documentsAfterUpload), profile.AddressReverificationRequired);
        if (overallAfterUpload == KycOverallStatus.Submitted && overallBeforeUpload != KycOverallStatus.Submitted)
        {
            await notificationService.NotifyKycSubmittedAsync(customerUserId, cancellationToken);
            await notificationService.NotifyNewKycSubmissionInQueueAsync(cancellationToken);
        }

        return UploadDocumentOutcome.Success(document.Id);
    }

    public async Task<DownloadUrlResult> GetDocumentDownloadUrlAsync(
        Guid requestingUserId, bool requesterIsOfficer, Guid documentId, CancellationToken cancellationToken)
    {
        var document = await dbContext.KycDocuments.FindAsync([documentId], cancellationToken);

        // Same failure for "doesn't exist" and "exists but isn't yours" -
        // the anti-enumeration principle already used for login/profile
        // elsewhere in this app, applied here so probing document ids can't
        // confirm another customer's document exists.
        if (document is null || (!requesterIsOfficer && document.CustomerUserId != requestingUserId))
        {
            return DownloadUrlResult.Failure("Document not found.");
        }

        var url = await fileStorage.GetPresignedDownloadUrlAsync(document.StorageKey, TimeSpan.FromMinutes(5), cancellationToken);

        await auditLogger.LogAsync(
            requestingUserId, null, AuditActions.DocumentAccessed, $"KYC {document.DocumentType} for customer {document.CustomerUserId}", cancellationToken);

        return DownloadUrlResult.Success(url);
    }

    public async Task<IReadOnlyList<KycQueueEntry>> GetQueueAsync(Guid callerUserId, CancellationToken cancellationToken)
    {
        var currentDocumentsByCustomer = (await dbContext.KycDocuments
            .Where(d => d.IsCurrent)
            .ToListAsync(cancellationToken))
            .GroupBy(d => d.CustomerUserId);

        // One query for every one of the caller's own pending requests,
        // rather than a per-row query inside the loop below.
        var myPendingCustomerIds = (await dbContext.KycAccessRequests
            .Where(r => r.RequestedByOfficerUserId == callerUserId && r.Status == KycAccessRequestStatus.Pending)
            .Select(r => r.CustomerUserId)
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var entries = new List<KycQueueEntry>();
        foreach (var group in currentDocumentsByCustomer)
        {
            var profile = await dbContext.CustomerProfiles
                .SingleOrDefaultAsync(p => p.UserId == group.Key, cancellationToken);
            if (profile is null)
            {
                continue;
            }

            var documentStatuses = ToDocumentStatuses(group.ToList());
            var overall = ComputeOverallStatus(documentStatuses, profile.AddressReverificationRequired);
            if (overall is not (KycOverallStatus.Submitted or KycOverallStatus.ReverificationRequired))
            {
                continue;
            }

            var user = await userManager.FindByIdAsync(group.Key.ToString());
            if (user is null)
            {
                continue;
            }

            var assignedToName = await ResolveDisplayNameAsync(profile.AssignedKycOfficerUserId);
            var oldestPending = group.Where(d => d.Status != DocumentStatus.Verified).Min(d => d.UploadedAtUtc);
            entries.Add(new KycQueueEntry(
                group.Key, profile.FullName, user.Email!, overall, oldestPending,
                profile.AssignedKycOfficerUserId, assignedToName, myPendingCustomerIds.Contains(group.Key)));
        }

        return entries.OrderBy(e => e.OldestPendingAtUtc).ToList();
    }

    /// <summary>Who an Admin/SubAdmin is allowed to push a case to directly - never arbitrary input, since AssignAsync re-derives and checks this same set server-side regardless of what the client sends.</summary>
    public async Task<IReadOnlyList<AssignableStaffEntry>> GetAssignableStaffAsync(
        Guid callerUserId, bool isMainAdmin, CancellationToken cancellationToken)
    {
        var results = new List<AssignableStaffEntry>();

        if (isMainAdmin)
        {
            foreach (var role in new[] { RoleNames.Officer, RoleNames.SubAdmin })
            {
                foreach (var user in await userManager.GetUsersInRoleAsync(role))
                {
                    var profile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == user.Id, cancellationToken);
                    results.Add(new AssignableStaffEntry(user.Id, profile?.FullName ?? user.Email!, user.Email!, role));
                }
            }
        }
        else
        {
            foreach (var officer in await userManager.GetUsersInRoleAsync(RoleNames.Officer))
            {
                var profile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == officer.Id, cancellationToken);
                if (profile?.CreatedByAdminUserId == callerUserId)
                {
                    results.Add(new AssignableStaffEntry(officer.Id, profile.FullName, officer.Email!, RoleNames.Officer));
                }
            }
        }

        return results.OrderBy(e => e.FullName).ToList();
    }

    public async Task<KycActionOutcome> AssignAsync(
        Guid actorUserId, bool isMainAdmin, Guid customerUserId, Guid assigneeUserId, CancellationToken cancellationToken)
    {
        var profile = await GetProfileOrThrowAsync(customerUserId, cancellationToken);

        if (!await IsValidAssigneeAsync(actorUserId, isMainAdmin, assigneeUserId, cancellationToken))
        {
            return KycActionOutcome.Failure("You are not allowed to assign this case to that user.", 403);
        }

        profile.AssignKycOfficer(assigneeUserId, clock.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);

        var assignee = await GetUserOrThrowAsync(assigneeUserId);
        await auditLogger.LogAsync(actorUserId, null, AuditActions.KycAssigned, $"Customer {customerUserId} -> {assignee.Email}", cancellationToken);

        if (assigneeUserId != actorUserId)
        {
            await notificationService.NotifyKycAssignedAsync(assigneeUserId, customerUserId, cancellationToken);
        }

        return KycActionOutcome.Success;
    }

    public async Task<KycActionOutcome> RequestAccessAsync(Guid officerUserId, Guid customerUserId, CancellationToken cancellationToken)
    {
        var profile = await GetProfileOrThrowAsync(customerUserId, cancellationToken);
        if (profile.AssignedKycOfficerUserId is not null)
        {
            return KycActionOutcome.Failure("This case is already assigned to someone.", 409);
        }

        var alreadyPending = await dbContext.KycAccessRequests.AnyAsync(
            r => r.CustomerUserId == customerUserId
                && r.RequestedByOfficerUserId == officerUserId
                && r.Status == KycAccessRequestStatus.Pending,
            cancellationToken);
        if (alreadyPending)
        {
            return KycActionOutcome.Failure("You already have a pending request for this case.", 409);
        }

        var staffProfile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == officerUserId, cancellationToken);
        if (staffProfile?.CreatedByAdminUserId is not { } routedToAdminUserId)
        {
            return KycActionOutcome.Failure("Could not determine who created your account.", 500);
        }

        var request = KycAccessRequest.Create(customerUserId, officerUserId, routedToAdminUserId, clock.UtcNow);
        dbContext.KycAccessRequests.Add(request);
        await dbContext.SaveChangesAsync(cancellationToken);

        var officer = await GetUserOrThrowAsync(officerUserId);
        await notificationService.NotifyKycAccessRequestedAsync(routedToAdminUserId, customerUserId, officer.Email!, cancellationToken);
        await auditLogger.LogAsync(officerUserId, officer.Email, AuditActions.KycAccessRequested, $"Customer {customerUserId}", cancellationToken);

        return KycActionOutcome.Success;
    }

    public async Task<IReadOnlyList<KycAccessRequestDto>> GetAccessRequestsAsync(Guid callerUserId, CancellationToken cancellationToken)
    {
        var requests = await dbContext.KycAccessRequests
            .Where(r => r.RoutedToAdminUserId == callerUserId)
            .OrderByDescending(r => r.RequestedAtUtc)
            .ToListAsync(cancellationToken);

        var result = new List<KycAccessRequestDto>();
        foreach (var request in requests)
        {
            var customerProfile = await dbContext.CustomerProfiles
                .SingleOrDefaultAsync(p => p.UserId == request.CustomerUserId, cancellationToken);
            var officerName = await ResolveDisplayNameAsync(request.RequestedByOfficerUserId);

            result.Add(new KycAccessRequestDto(
                request.Id,
                request.CustomerUserId,
                customerProfile?.FullName ?? "Unknown customer",
                request.RequestedByOfficerUserId,
                officerName ?? "Unknown officer",
                request.Status.ToString(),
                request.RequestedAtUtc,
                request.DecidedAtUtc,
                request.DecisionNote));
        }

        return result;
    }

    public async Task<KycActionOutcome> DecideAccessRequestAsync(
        Guid deciderUserId, Guid requestId, bool approve, string? note, CancellationToken cancellationToken)
    {
        var request = await dbContext.KycAccessRequests.FindAsync([requestId], cancellationToken);
        if (request is null || request.RoutedToAdminUserId != deciderUserId)
        {
            return KycActionOutcome.Failure("Request not found.", 404);
        }

        if (request.Status != KycAccessRequestStatus.Pending)
        {
            return KycActionOutcome.Failure("This request has already been decided.", 409);
        }

        var profile = await GetProfileOrThrowAsync(request.CustomerUserId, cancellationToken);

        // Someone else grabbed this case (direct assignment, or another
        // request approved first) while this one sat pending - auto-decline
        // with a clear reason instead of silently overwriting the existing
        // assignment.
        if (approve && profile.AssignedKycOfficerUserId is not null)
        {
            request.Reject(deciderUserId, "This case was already assigned to someone else in the meantime.", clock.UtcNow);
            await dbContext.SaveChangesAsync(cancellationToken);
            return KycActionOutcome.Failure("This case has already been assigned to someone else - the request was automatically declined.", 409);
        }

        if (approve)
        {
            request.Approve(deciderUserId, clock.UtcNow);
            profile.AssignKycOfficer(request.RequestedByOfficerUserId, clock.UtcNow);
        }
        else
        {
            request.Reject(deciderUserId, note, clock.UtcNow);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationService.NotifyKycAccessDecidedAsync(
            request.RequestedByOfficerUserId, request.CustomerUserId, approve, note, cancellationToken);
        await auditLogger.LogAsync(
            deciderUserId,
            null,
            approve ? AuditActions.KycAccessApproved : AuditActions.KycAccessRejected,
            $"Customer {request.CustomerUserId}, officer {request.RequestedByOfficerUserId}",
            cancellationToken);

        return KycActionOutcome.Success;
    }

    public async Task<DocumentDecisionOutcome> VerifyDocumentAsync(
        Guid officerUserId, Guid documentId, CancellationToken cancellationToken)
    {
        var document = await dbContext.KycDocuments.FindAsync([documentId], cancellationToken);
        if (document is null || !document.IsCurrent)
        {
            return DocumentDecisionOutcome.Failure("Document not found.");
        }

        if (IsSameUnderlyingPerson(officerUserId, document.CustomerUserId))
        {
            return DocumentDecisionOutcome.Failure("You cannot verify your own account's documents.", 403);
        }

        var customerProfile = await GetProfileOrThrowAsync(document.CustomerUserId, cancellationToken);

        // Deliberately no Admin bypass here (unlike BR-07 elsewhere in the
        // app) - the whole point of the assignment system is that NOBODY,
        // Admin included, acts on a case until they've claimed it, either by
        // being pushed it directly or by having a per-case access request
        // approved. See AssignAsync/DecideAccessRequestAsync.
        if (customerProfile.AssignedKycOfficerUserId != officerUserId)
        {
            return DocumentDecisionOutcome.Failure("This customer's KYC case is not assigned to you.", 403);
        }

        var documentsBeforeVerify = await dbContext.KycDocuments
            .Where(d => d.CustomerUserId == document.CustomerUserId && d.IsCurrent)
            .ToListAsync(cancellationToken);
        var overallBeforeVerify = ComputeOverallStatus(ToDocumentStatuses(documentsBeforeVerify), customerProfile.AddressReverificationRequired);

        var now = clock.UtcNow;
        document.Verify(officerUserId, now);

        // KYC-08: verifying a re-uploaded address proof is what actually
        // clears the ReverificationRequired state.
        if (document.DocumentType == KycDocumentType.AddressProof)
        {
            customerProfile.ClearAddressReverificationRequired(now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var overallAfterVerify = ComputeOverallStatus(ToDocumentStatuses(documentsBeforeVerify), customerProfile.AddressReverificationRequired);
        if (overallAfterVerify == KycOverallStatus.Verified && overallBeforeVerify != KycOverallStatus.Verified)
        {
            await notificationService.NotifyKycVerifiedAsync(document.CustomerUserId, cancellationToken);
        }

        await auditLogger.LogAsync(
            officerUserId, null, AuditActions.KycDocumentVerified, $"{document.DocumentType} for customer {document.CustomerUserId}", cancellationToken);

        return DocumentDecisionOutcome.Success;
    }

    public async Task<DocumentDecisionOutcome> RejectDocumentAsync(
        Guid officerUserId,
        Guid documentId,
        DocumentRejectionReasonCode reasonCode,
        string? comment,
        CancellationToken cancellationToken)
    {
        var document = await dbContext.KycDocuments.FindAsync([documentId], cancellationToken);
        if (document is null || !document.IsCurrent)
        {
            return DocumentDecisionOutcome.Failure("Document not found.");
        }

        if (IsSameUnderlyingPerson(officerUserId, document.CustomerUserId))
        {
            return DocumentDecisionOutcome.Failure("You cannot reject your own account's documents.", 403);
        }

        var customerProfile = await GetProfileOrThrowAsync(document.CustomerUserId, cancellationToken);
        if (customerProfile.AssignedKycOfficerUserId != officerUserId)
        {
            return DocumentDecisionOutcome.Failure("This customer's KYC case is not assigned to you.", 403);
        }

        document.Reject(officerUserId, reasonCode, comment, clock.UtcNow);

        if (reasonCode == DocumentRejectionReasonCode.SuspectedTampering)
        {
            logger.LogWarning(
                "KYC document {DocumentId} for user {UserId} rejected as SUSPECTED_TAMPERING - flagged for fraud review.",
                documentId,
                document.CustomerUserId);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationService.NotifyKycRejectedAsync(
            document.CustomerUserId, document.DocumentType.ToString(), document.GetCustomerFacingRejectionReason()!, cancellationToken);

        await auditLogger.LogAsync(
            officerUserId, null, AuditActions.KycDocumentRejected,
            $"{document.DocumentType} for customer {document.CustomerUserId}: {reasonCode}", cancellationToken);

        return DocumentDecisionOutcome.Success;
    }

    private static List<KycDocumentStatus> ToDocumentStatuses(List<KycDocument> currentDocuments) =>
        Enum.GetValues<KycDocumentType>()
            .Select(type =>
            {
                var doc = currentDocuments.FirstOrDefault(d => d.DocumentType == type);
                return new KycDocumentStatus(
                    type,
                    doc?.Id,
                    doc?.Status,
                    doc?.RejectionReasonCode,
                    doc?.GetCustomerFacingRejectionReason(),
                    doc?.UploadedAtUtc);
            })
            .ToList();

    /// <summary>KYC-02/KYC-08's state machine, derived from the 4 required documents' current statuses - see CustomerProfile.AddressReverificationRequired's doc comment for why this isn't stored directly.</summary>
    private static KycOverallStatus ComputeOverallStatus(IReadOnlyList<KycDocumentStatus> documents, bool addressReverificationRequired)
    {
        if (documents.Any(d => d.Status is null))
        {
            return KycOverallStatus.NotStarted; // not all 4 required documents have been uploaded yet
        }

        if (documents.Any(d => d.Status == DocumentStatus.Rejected))
        {
            return KycOverallStatus.Rejected;
        }

        if (documents.All(d => d.Status == DocumentStatus.Verified))
        {
            return addressReverificationRequired ? KycOverallStatus.ReverificationRequired : KycOverallStatus.Verified;
        }

        return KycOverallStatus.Submitted;
    }

    private static string ExtensionFor(byte[] header) =>
        header[0] switch
        {
            0x25 => "pdf",
            0xFF => "jpg",
            _ => "png",
        };

    private async Task<ApplicationUser> GetUserOrThrowAsync(Guid userId) =>
        await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"No Identity user found for {userId}.");

    private async Task<CustomerProfile> GetProfileOrThrowAsync(Guid userId, CancellationToken cancellationToken) =>
        await dbContext.CustomerProfiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw new InvalidOperationException($"No CustomerProfile found for user {userId}.");

    /// <summary>
    /// BR-14: Identity enforces a unique email per account (see
    /// RequireUniqueEmail in DependencyInjection.cs), and AdminService
    /// refuses to create a staff account for an email that already has one
    /// - so the only way a staff member could be "their own" customer is
    /// the same Identity user id holding both.
    /// </summary>
    private static bool IsSameUnderlyingPerson(Guid officerUserId, Guid customerUserId) =>
        officerUserId == customerUserId;

    private async Task<bool> IsValidAssigneeAsync(
        Guid actorUserId, bool isMainAdmin, Guid assigneeUserId, CancellationToken cancellationToken)
    {
        // Whoever is doing the assigning can always assign to themself.
        if (assigneeUserId == actorUserId)
        {
            return true;
        }

        var assignee = await userManager.FindByIdAsync(assigneeUserId.ToString());
        if (assignee is null)
        {
            return false;
        }

        if (isMainAdmin)
        {
            return await userManager.IsInRoleAsync(assignee, RoleNames.Officer)
                || await userManager.IsInRoleAsync(assignee, RoleNames.SubAdmin);
        }

        // A SubAdmin can only push a case to an Officer it personally created.
        var assigneeProfile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == assigneeUserId, cancellationToken);
        return assigneeProfile?.CreatedByAdminUserId == actorUserId && await userManager.IsInRoleAsync(assignee, RoleNames.Officer);
    }

    private async Task<string?> ResolveDisplayNameAsync(Guid? userId, CancellationToken cancellationToken = default)
    {
        if (userId is null)
        {
            return null;
        }

        var profile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (profile is not null)
        {
            return profile.FullName;
        }

        var user = await userManager.FindByIdAsync(userId.Value.ToString());
        return user?.Email;
    }
}
