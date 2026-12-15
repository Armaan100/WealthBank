using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Applications;
using WealthBank.Application.Features.Kyc;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Identity;
using WealthBank.Infrastructure.Persistence;

namespace WealthBank.Infrastructure.Applications;

public sealed class ApplicationService(
    UserManager<ApplicationUser> userManager,
    AppDbContext dbContext,
    IFileStorage fileStorage,
    IMalwareScanner malwareScanner,
    IKycService kycService,
    INotificationService notificationService,
    IAuditLogger auditLogger,
    IClock clock,
    ILogger<ApplicationService> logger) : IApplicationService
{
    public async Task<IReadOnlyList<ProductSummary>> GetCatalogAsync(CancellationToken cancellationToken)
    {
        var products = await dbContext.Products.Where(p => p.IsActive).ToListAsync(cancellationToken);
        return products.Select(ToSummary).ToList();
    }

    public async Task<ProductDetailResult?> GetProductDetailAsync(string productCode, CancellationToken cancellationToken)
    {
        var product = await FindProductAsync(productCode, cancellationToken);
        return product is null ? null : ToDetail(product);
    }

    public async Task<EligibilityCheckResult> CheckEligibilityAsync(Guid customerUserId, string productCode, CancellationToken cancellationToken)
    {
        var product = await FindProductAsync(productCode, cancellationToken);
        if (product is null)
        {
            return new EligibilityCheckResult(false, ["Product not found."]);
        }

        var profile = await GetProfileOrThrowAsync(customerUserId, cancellationToken);
        if (!profile.IsComplete)
        {
            return new EligibilityCheckResult(false, ["Complete your profile before checking eligibility."]);
        }

        var reasons = new List<string>();
        var age = Age(profile.DateOfBirth!.Value);

        if (age < product.MinAge)
        {
            reasons.Add($"You must be at least {product.MinAge} years old for this product.");
        }

        if (product.MaxAge is not null && age > product.MaxAge)
        {
            reasons.Add($"This product is only available up to age {product.MaxAge}.");
        }

        if (product.MinAnnualIncome is not null && (profile.AnnualIncome ?? 0) < product.MinAnnualIncome)
        {
            reasons.Add($"You need an annual income of at least {product.MinAnnualIncome:N0} for this product.");
        }

        if (product.RequiresEmployment && profile.Employment is not (EmploymentType.Salaried or EmploymentType.SelfEmployed))
        {
            reasons.Add("This product requires the applicant to be employed or self-employed.");
        }

        return new EligibilityCheckResult(reasons.Count == 0, reasons);
    }

    public async Task<StartDraftOutcome> StartOrResumeDraftAsync(Guid customerUserId, string productCode, CancellationToken cancellationToken)
    {
        var product = await FindProductAsync(productCode, cancellationToken);
        if (product is null)
        {
            return StartDraftOutcome.Failure("Product not found.", 404);
        }

        var existing = await dbContext.Applications
            .Where(a => a.CustomerUserId == customerUserId && a.ProductCode == product.Code)
            .Where(a => a.Status != ApplicationStatus.Withdrawn
                && a.Status != ApplicationStatus.Rejected
                && a.Status != ApplicationStatus.Expired
                && a.Status != ApplicationStatus.Approved)
            .ToListAsync(cancellationToken);

        var draft = existing.FirstOrDefault(a => a.Status == ApplicationStatus.Draft);
        if (draft is not null)
        {
            return StartDraftOutcome.Success(draft.Id);
        }

        // APP-07: a non-Draft, non-terminal application for this product already exists.
        if (existing.Count > 0)
        {
            return StartDraftOutcome.Failure("You already have an active application for this product.", 409);
        }

        var application = ProductApplication.StartDraft(customerUserId, product.Code, clock.UtcNow);
        dbContext.Applications.Add(application);
        await dbContext.SaveChangesAsync(cancellationToken);
        return StartDraftOutcome.Success(application.Id);
    }

    public async Task<ApplicationActionOutcome> SaveDraftAsync(
        Guid customerUserId, Guid applicationId, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null || application.CustomerUserId != customerUserId)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        if (application.Status != ApplicationStatus.Draft)
        {
            return ApplicationActionOutcome.Failure("This application can no longer be edited.", 409);
        }

        var errors = ProductFieldCatalog.Validate(application.ProductCode, fields);
        if (errors.Count > 0)
        {
            return ApplicationActionOutcome.Failure(string.Join(" ", errors), 400);
        }

        application.SaveDraft(JsonSerializer.Serialize(fields), clock.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ApplicationActionOutcome.Success;
    }

    public async Task<UploadDocumentOutcome> UploadProductDocumentAsync(
        Guid customerUserId,
        Guid applicationId,
        ProductDocumentType documentType,
        Stream content,
        string contentType,
        long sizeBytes,
        CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null || application.CustomerUserId != customerUserId)
        {
            return UploadDocumentOutcome.Failure("Application not found.");
        }

        // DOC-01, re-opened for DocumentsRequired: BO-05's whole point is
        // letting the customer fix exactly this, so uploading can't stay
        // Draft-only once that state exists.
        if (application.Status is not (ApplicationStatus.Draft or ApplicationStatus.DocumentsRequired))
        {
            return UploadDocumentOutcome.Failure("Documents can only be uploaded while the application is a draft or documents have been requested.");
        }

        var product = await FindProductAsync(application.ProductCode, cancellationToken);
        if (product is null || !product.RequiredProductDocuments.Contains(documentType))
        {
            return UploadDocumentOutcome.Failure("This product does not require that document.");
        }

        // BR-10: 3 versions per document type per application, counting every
        // version ever uploaded (current + superseded), not just the live one.
        var existingVersionCount = await dbContext.ApplicationDocuments
            .CountAsync(d => d.ApplicationId == applicationId && d.DocumentType == documentType, cancellationToken);
        if (existingVersionCount >= 3)
        {
            return UploadDocumentOutcome.Failure(
                "You've reached the re-upload limit for this document. Please raise a support ticket for help.");
        }

        if (sizeBytes > FileSignatureValidator.MaxSizeBytes)
        {
            return UploadDocumentOutcome.Failure("File is too large. Maximum size is 5 MB.");
        }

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
            logger.LogWarning("Rejected product document upload for application {ApplicationId}: failed malware scan.", applicationId);
            return UploadDocumentOutcome.Failure("This file could not be accepted. Please try a different file.");
        }

        var now = clock.UtcNow;
        var contentLength = buffer.Length;
        var storageKey = $"applications/{applicationId}/{documentType}/{Guid.NewGuid()}.{ExtensionFor(header)}";
        await fileStorage.UploadAsync(storageKey, buffer, contentType, cancellationToken);

        var previousCurrent = await dbContext.ApplicationDocuments
            .Where(d => d.ApplicationId == applicationId && d.DocumentType == documentType && d.IsCurrent)
            .ToListAsync(cancellationToken);
        foreach (var old in previousCurrent)
        {
            old.MarkSuperseded();
        }

        var document = ApplicationDocument.Upload(applicationId, documentType, storageKey, contentType, contentLength, now);
        dbContext.ApplicationDocuments.Add(document);
        await dbContext.SaveChangesAsync(cancellationToken);

        return UploadDocumentOutcome.Success(document.Id);
    }

    public async Task<ApplicationActionOutcome> DeleteProductDocumentAsync(
        Guid customerUserId, Guid applicationId, Guid documentId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null || application.CustomerUserId != customerUserId)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        if (application.Status != ApplicationStatus.Draft)
        {
            return ApplicationActionOutcome.Failure("Documents can only be removed while the application is a draft.", 409);
        }

        var document = await dbContext.ApplicationDocuments.FindAsync([documentId], cancellationToken);
        if (document is null || document.ApplicationId != applicationId || !document.IsCurrent)
        {
            return ApplicationActionOutcome.Failure("Document not found.", 404);
        }

        // DOC-03: a genuine delete, not FILE-04's supersede-and-keep - this
        // document never belonged to a submitted application, so there's
        // nothing to audit.
        await fileStorage.DeleteAsync(document.StorageKey, cancellationToken);
        dbContext.ApplicationDocuments.Remove(document);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ApplicationActionOutcome.Success;
    }

    public async Task<DownloadUrlResult> GetDocumentDownloadUrlAsync(
        Guid requestingUserId, bool requesterIsOfficer, Guid documentId, CancellationToken cancellationToken)
    {
        var document = await dbContext.ApplicationDocuments.FindAsync([documentId], cancellationToken);
        if (document is null)
        {
            return DownloadUrlResult.Failure("Document not found.");
        }

        var application = await dbContext.Applications.FindAsync([document.ApplicationId], cancellationToken);
        if (application is null || (!requesterIsOfficer && application.CustomerUserId != requestingUserId))
        {
            return DownloadUrlResult.Failure("Document not found.");
        }

        var url = await fileStorage.GetPresignedDownloadUrlAsync(document.StorageKey, TimeSpan.FromMinutes(5), cancellationToken);

        await auditLogger.LogAsync(
            requestingUserId, null, AuditActions.DocumentAccessed, $"{document.DocumentType} for application {document.ApplicationId}", cancellationToken);

        return DownloadUrlResult.Success(url);
    }

    public async Task<ApplicationActionOutcome> SubmitApplicationAsync(Guid customerUserId, Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null || application.CustomerUserId != customerUserId)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        if (application.Status != ApplicationStatus.Draft)
        {
            return ApplicationActionOutcome.Failure("This application has already been submitted.", 409);
        }

        var profile = await GetProfileOrThrowAsync(customerUserId, cancellationToken);
        if (!profile.IsComplete)
        {
            return ApplicationActionOutcome.Failure("Complete your profile before submitting an application.", 400);
        }

        // BR-04: a verified email is required to submit, not just to register.
        var user = await GetUserOrThrowAsync(customerUserId);
        if (!user.EmailConfirmed)
        {
            return ApplicationActionOutcome.Failure("Verify your email address before submitting an application.", 400);
        }

        // KYC-04: submitting only needs KYC >= Submitted, not Verified.
        var kycStatus = await kycService.GetStatusAsync(customerUserId, cancellationToken);
        if (kycStatus.OverallStatus == KycOverallStatus.NotStarted)
        {
            return ApplicationActionOutcome.Failure("Submit your KYC documents before applying.", 400);
        }

        var product = await FindProductAsync(application.ProductCode, cancellationToken);
        if (product is null)
        {
            return ApplicationActionOutcome.Failure("Product not found.", 404);
        }

        var currentDocuments = await dbContext.ApplicationDocuments
            .Where(d => d.ApplicationId == applicationId && d.IsCurrent)
            .ToListAsync(cancellationToken);

        // DOC-02.
        var missingDocuments = product.RequiredProductDocuments
            .Where(required => !currentDocuments.Any(d => d.DocumentType == required))
            .ToList();
        if (missingDocuments.Count > 0)
        {
            return ApplicationActionOutcome.Failure(
                $"Upload all required documents before submitting: {string.Join(", ", missingDocuments)}.", 400);
        }

        var fields = string.IsNullOrWhiteSpace(application.ExtraFieldsJson)
            ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(application.ExtraFieldsJson) ?? [];

        var fieldErrors = ProductFieldCatalog.Validate(application.ProductCode, fields);
        if (fieldErrors.Count > 0)
        {
            return ApplicationActionOutcome.Failure(string.Join(" ", fieldErrors), 400);
        }

        var now = clock.UtcNow;

        // BR-11: atomic per-year upsert, so the numeric part resets to 1
        // each year instead of climbing forever, without racing under
        // concurrent submits (Postgres row-level locking serializes it).
        // ToListAsync, not FirstAsync: a data-modifying CTE is non-composable
        // (Postgres requires it at the statement's top level), so EF can't add
        // FirstAsync's own LIMIT wrapper around it - this runs the SQL as-is
        // and takes the single row in .NET instead.
        var sequenceRows = await dbContext.Database
            .SqlQueryRaw<long>(
                """
                WITH upsert AS (
                    INSERT INTO application_reference_counters (year, last_value)
                    VALUES ({0}, 1)
                    ON CONFLICT (year) DO UPDATE SET last_value = application_reference_counters.last_value + 1
                    RETURNING last_value
                )
                SELECT last_value AS "Value" FROM upsert
                """,
                now.Year)
            .ToListAsync(cancellationToken);
        var sequence = sequenceRows[0];
        var referenceNumber = $"APP-{now.Year}-{sequence:D6}";

        var snapshot = BuildProfileSnapshot(profile, user.Email!);
        application.Submit(referenceNumber, JsonSerializer.Serialize(snapshot), JsonSerializer.Serialize(fields), now);

        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationService.NotifyApplicationSubmittedAsync(customerUserId, applicationId, referenceNumber, product.Name, cancellationToken);

        return ApplicationActionOutcome.Success;
    }

    public async Task<ApplicationActionOutcome> WithdrawApplicationAsync(Guid customerUserId, Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null || application.CustomerUserId != customerUserId)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        try
        {
            application.Withdraw(customerUserId, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return ApplicationActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return ApplicationActionOutcome.Success;
    }

    public async Task<ApplicationActionOutcome> ResubmitAsync(Guid customerUserId, Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null || application.CustomerUserId != customerUserId)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        var assignedOfficerUserId = application.AssignedOfficerUserId;

        try
        {
            application.ResubmitAfterDocuments(customerUserId, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return ApplicationActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (assignedOfficerUserId is not null)
        {
            await notificationService.NotifyCustomerResubmittedAsync(
                assignedOfficerUserId.Value, applicationId, application.ReferenceNumber!, cancellationToken);
        }

        return ApplicationActionOutcome.Success;
    }

    public async Task<IReadOnlyList<ApplicationQueueEntry>> GetQueueAsync(
        Guid officerUserId, ApplicationQueueFilter filter, CancellationToken cancellationToken)
    {
        var query = dbContext.Applications.AsQueryable()
            .Where(a => a.Status == ApplicationStatus.Submitted
                || a.Status == ApplicationStatus.UnderReview
                || a.Status == ApplicationStatus.DocumentsRequired);

        if (filter.Status is not null)
        {
            query = query.Where(a => a.Status == filter.Status);
        }

        if (!string.IsNullOrWhiteSpace(filter.ProductCode))
        {
            var productCode = filter.ProductCode.ToUpperInvariant();
            query = query.Where(a => a.ProductCode == productCode);
        }

        if (filter.AssignedToMeOnly)
        {
            query = query.Where(a => a.AssignedOfficerUserId == officerUserId);
        }

        var applications = await query.ToListAsync(cancellationToken);
        var products = await dbContext.Products.ToDictionaryAsync(p => p.Code, cancellationToken);
        var now = clock.UtcNow;

        // One query for every one of the caller's own pending requests, rather than a per-row query inside the loop below.
        var myPendingApplicationIds = (await dbContext.ApplicationAccessRequests
            .Where(r => r.RequestedByOfficerUserId == officerUserId && r.Status == ApplicationAccessRequestStatus.Pending)
            .Select(r => r.ApplicationId)
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var entries = new List<ApplicationQueueEntry>();
        foreach (var application in applications)
        {
            var profile = await dbContext.CustomerProfiles
                .SingleOrDefaultAsync(p => p.UserId == application.CustomerUserId, cancellationToken);

            // BO-07: SLA only applies to states where an OFFICER's action is
            // pending - DocumentsRequired is waiting on the customer instead.
            var waitingHours = (now - application.UpdatedAtUtc).TotalHours;
            var isOverSla = waitingHours > 48
                && application.Status is ApplicationStatus.Submitted or ApplicationStatus.UnderReview;

            var assignedOfficerName = await ResolveDisplayNameAsync(application.AssignedOfficerUserId, cancellationToken);
            var kycStatus = await kycService.GetStatusAsync(application.CustomerUserId, cancellationToken);

            entries.Add(new ApplicationQueueEntry(
                application.Id,
                application.ReferenceNumber,
                application.ProductCode,
                products.TryGetValue(application.ProductCode, out var product) ? product.Name : application.ProductCode,
                application.Status,
                application.CustomerUserId,
                profile?.FullName ?? "Unknown",
                application.AssignedOfficerUserId,
                assignedOfficerName,
                myPendingApplicationIds.Contains(application.Id),
                kycStatus.OverallStatus == KycOverallStatus.Verified,
                application.UpdatedAtUtc,
                waitingHours,
                isOverSla));
        }

        return entries.OrderByDescending(e => e.WaitingHours).ToList();
    }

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

    public async Task<ApplicationActionOutcome> AssignAsync(
        Guid actorUserId, bool isMainAdmin, Guid applicationId, Guid assigneeUserId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        if (!await IsValidAssigneeAsync(actorUserId, isMainAdmin, assigneeUserId, cancellationToken))
        {
            return ApplicationActionOutcome.Failure("You are not allowed to assign this application to that user.", 403);
        }

        var kycError = await CheckCustomerKycVerifiedAsync(application.CustomerUserId, cancellationToken);
        if (kycError is not null)
        {
            return kycError;
        }

        try
        {
            application.AssignOfficer(assigneeUserId, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return ApplicationActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var assignee = await GetUserOrThrowAsync(assigneeUserId);
        await auditLogger.LogAsync(
            actorUserId, null, AuditActions.ApplicationAssigned, $"{application.ReferenceNumber} -> {assignee.Email}", cancellationToken);

        if (assigneeUserId != actorUserId)
        {
            await notificationService.NotifyApplicationAssignedAsync(assigneeUserId, applicationId, application.ReferenceNumber!, cancellationToken);
        }

        return ApplicationActionOutcome.Success;
    }

    public async Task<ApplicationActionOutcome> RequestAccessAsync(Guid officerUserId, Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        if (application.AssignedOfficerUserId is not null)
        {
            return ApplicationActionOutcome.Failure("This application is already assigned to someone.", 409);
        }

        var kycError = await CheckCustomerKycVerifiedAsync(application.CustomerUserId, cancellationToken);
        if (kycError is not null)
        {
            return kycError;
        }

        var alreadyPending = await dbContext.ApplicationAccessRequests.AnyAsync(
            r => r.ApplicationId == applicationId
                && r.RequestedByOfficerUserId == officerUserId
                && r.Status == ApplicationAccessRequestStatus.Pending,
            cancellationToken);
        if (alreadyPending)
        {
            return ApplicationActionOutcome.Failure("You already have a pending request for this application.", 409);
        }

        var staffProfile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == officerUserId, cancellationToken);
        if (staffProfile?.CreatedByAdminUserId is not { } routedToAdminUserId)
        {
            return ApplicationActionOutcome.Failure("Could not determine who created your account.", 500);
        }

        var request = ApplicationAccessRequest.Create(
            applicationId, application.CustomerUserId, officerUserId, routedToAdminUserId, clock.UtcNow);
        dbContext.ApplicationAccessRequests.Add(request);
        await dbContext.SaveChangesAsync(cancellationToken);

        var officer = await GetUserOrThrowAsync(officerUserId);
        await notificationService.NotifyApplicationAccessRequestedAsync(routedToAdminUserId, applicationId, officer.Email!, cancellationToken);
        await auditLogger.LogAsync(
            officerUserId, officer.Email, AuditActions.ApplicationAccessRequested, $"Application {applicationId}", cancellationToken);

        return ApplicationActionOutcome.Success;
    }

    public async Task<IReadOnlyList<ApplicationAccessRequestDto>> GetAccessRequestsAsync(Guid callerUserId, CancellationToken cancellationToken)
    {
        var requests = await dbContext.ApplicationAccessRequests
            .Where(r => r.RoutedToAdminUserId == callerUserId)
            .OrderByDescending(r => r.RequestedAtUtc)
            .ToListAsync(cancellationToken);

        var result = new List<ApplicationAccessRequestDto>();
        foreach (var request in requests)
        {
            var application = await dbContext.Applications.FindAsync([request.ApplicationId], cancellationToken);
            var customerProfile = await dbContext.CustomerProfiles
                .SingleOrDefaultAsync(p => p.UserId == request.CustomerUserId, cancellationToken);
            var officerName = await ResolveDisplayNameAsync(request.RequestedByOfficerUserId, cancellationToken);

            result.Add(new ApplicationAccessRequestDto(
                request.Id,
                request.ApplicationId,
                application?.ReferenceNumber,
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

    public async Task<ApplicationActionOutcome> DecideAccessRequestAsync(
        Guid deciderUserId, Guid requestId, bool approve, string? note, CancellationToken cancellationToken)
    {
        var request = await dbContext.ApplicationAccessRequests.FindAsync([requestId], cancellationToken);
        if (request is null || request.RoutedToAdminUserId != deciderUserId)
        {
            return ApplicationActionOutcome.Failure("Request not found.", 404);
        }

        if (request.Status != ApplicationAccessRequestStatus.Pending)
        {
            return ApplicationActionOutcome.Failure("This request has already been decided.", 409);
        }

        var application = await dbContext.Applications.FindAsync([request.ApplicationId], cancellationToken);
        if (application is null)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        // Someone else grabbed this application (direct assignment, or another
        // request approved first) while this one sat pending - auto-decline
        // with a clear reason instead of silently overwriting the existing assignment.
        if (approve && application.AssignedOfficerUserId is not null)
        {
            request.Reject(deciderUserId, "This application was already assigned to someone else in the meantime.", clock.UtcNow);
            await dbContext.SaveChangesAsync(cancellationToken);
            return ApplicationActionOutcome.Failure(
                "This application has already been assigned to someone else - the request was automatically declined.", 409);
        }

        if (approve)
        {
            request.Approve(deciderUserId, clock.UtcNow);
            application.AssignOfficer(request.RequestedByOfficerUserId, clock.UtcNow);
        }
        else
        {
            request.Reject(deciderUserId, note, clock.UtcNow);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationService.NotifyApplicationAccessDecidedAsync(
            request.RequestedByOfficerUserId, request.ApplicationId, approve, note, cancellationToken);
        await auditLogger.LogAsync(
            deciderUserId,
            null,
            approve ? AuditActions.ApplicationAccessApproved : AuditActions.ApplicationAccessRejected,
            $"Application {request.ApplicationId}, officer {request.RequestedByOfficerUserId}",
            cancellationToken);

        return ApplicationActionOutcome.Success;
    }

    public async Task<DocumentDecisionOutcome> VerifyProductDocumentAsync(Guid officerUserId, Guid documentId, CancellationToken cancellationToken)
    {
        var document = await dbContext.ApplicationDocuments.FindAsync([documentId], cancellationToken);
        if (document is null || !document.IsCurrent)
        {
            return DocumentDecisionOutcome.Failure("Document not found.");
        }

        var assignmentError = await CheckAssignedToOfficerAsync(document.ApplicationId, officerUserId, cancellationToken);
        if (assignmentError is not null)
        {
            return assignmentError;
        }

        document.Verify(officerUserId, clock.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);
        return DocumentDecisionOutcome.Success;
    }

    public async Task<DocumentDecisionOutcome> RejectProductDocumentAsync(
        Guid officerUserId, Guid documentId, DocumentRejectionReasonCode reasonCode, string? comment, CancellationToken cancellationToken)
    {
        var document = await dbContext.ApplicationDocuments.FindAsync([documentId], cancellationToken);
        if (document is null || !document.IsCurrent)
        {
            return DocumentDecisionOutcome.Failure("Document not found.");
        }

        var assignmentError = await CheckAssignedToOfficerAsync(document.ApplicationId, officerUserId, cancellationToken);
        if (assignmentError is not null)
        {
            return assignmentError;
        }

        document.Reject(officerUserId, reasonCode, comment, clock.UtcNow);

        if (reasonCode == DocumentRejectionReasonCode.SuspectedTampering)
        {
            logger.LogWarning(
                "Product document {DocumentId} for application {ApplicationId} rejected as SUSPECTED_TAMPERING - flagged for fraud review.",
                documentId,
                document.ApplicationId);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return DocumentDecisionOutcome.Success;
    }

    public async Task<ApplicationActionOutcome> RequestDocumentsAsync(
        Guid officerUserId, Guid applicationId, string customerVisibleComment, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        // BR-14.
        if (IsSameUnderlyingPerson(officerUserId, application.CustomerUserId))
        {
            return ApplicationActionOutcome.Failure("You cannot act on your own account's application.", 403);
        }

        // Deliberately no Admin bypass here (unlike the old BR-07), same as KYC: only the officer this
        // application is currently assigned to - via AssignAsync/DecideAccessRequestAsync - can act on it.
        if (application.AssignedOfficerUserId != officerUserId)
        {
            return ApplicationActionOutcome.Failure("This application is not assigned to you.", 403);
        }

        try
        {
            application.RequestDocuments(officerUserId, customerVisibleComment, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return ApplicationActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationService.NotifyDocumentsRequiredAsync(
            application.CustomerUserId, applicationId, application.ReferenceNumber!, customerVisibleComment, cancellationToken);

        await auditLogger.LogAsync(
            officerUserId, null, AuditActions.ApplicationStatusChanged, $"{application.ReferenceNumber} -> DocumentsRequired", cancellationToken);

        return ApplicationActionOutcome.Success;
    }

    public async Task<ApplicationActionOutcome> ApproveApplicationAsync(Guid officerUserId, Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        // BR-14.
        if (IsSameUnderlyingPerson(officerUserId, application.CustomerUserId))
        {
            return ApplicationActionOutcome.Failure("You cannot act on your own account's application.", 403);
        }

        // No Admin bypass - see RequestDocumentsAsync's comment.
        if (application.AssignedOfficerUserId != officerUserId)
        {
            return ApplicationActionOutcome.Failure("This application is not assigned to you.", 403);
        }

        if (application.Status != ApplicationStatus.UnderReview)
        {
            return ApplicationActionOutcome.Failure($"Cannot approve an application in status {application.Status}.", 409);
        }

        // BO-06: approval requires KYC Verified (not just >= Submitted, unlike KYC-04's rule for SUBMITTING) and every product document Verified.
        var kycStatus = await kycService.GetStatusAsync(application.CustomerUserId, cancellationToken);
        if (kycStatus.OverallStatus != KycOverallStatus.Verified)
        {
            return ApplicationActionOutcome.Failure("Customer KYC must be Verified before this application can be approved.", 400);
        }

        var product = await FindProductAsync(application.ProductCode, cancellationToken);
        var currentDocuments = await dbContext.ApplicationDocuments
            .Where(d => d.ApplicationId == applicationId && d.IsCurrent)
            .ToListAsync(cancellationToken);

        var unverified = (product?.RequiredProductDocuments ?? [])
            .Where(type => currentDocuments.FirstOrDefault(d => d.DocumentType == type)?.Status != DocumentStatus.Verified)
            .ToList();
        if (unverified.Count > 0)
        {
            return ApplicationActionOutcome.Failure(
                $"All product documents must be verified before approval: {string.Join(", ", unverified)}.", 400);
        }

        application.Approve(officerUserId, clock.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationService.NotifyApplicationApprovedAsync(
            application.CustomerUserId, applicationId, application.ReferenceNumber!, cancellationToken);

        await auditLogger.LogAsync(
            officerUserId, null, AuditActions.ApplicationStatusChanged, $"{application.ReferenceNumber} -> Approved", cancellationToken);

        return ApplicationActionOutcome.Success;
    }

    public async Task<ApplicationActionOutcome> RejectApplicationAsync(
        Guid officerUserId, Guid applicationId, ApplicationRejectionReasonCode reasonCode, string? internalNote, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null)
        {
            return ApplicationActionOutcome.Failure("Application not found.", 404);
        }

        // BR-14.
        if (IsSameUnderlyingPerson(officerUserId, application.CustomerUserId))
        {
            return ApplicationActionOutcome.Failure("You cannot act on your own account's application.", 403);
        }

        // No Admin bypass - see RequestDocumentsAsync's comment.
        if (application.AssignedOfficerUserId != officerUserId)
        {
            return ApplicationActionOutcome.Failure("This application is not assigned to you.", 403);
        }

        try
        {
            application.Reject(officerUserId, reasonCode, internalNote, clock.UtcNow);
        }
        catch (InvalidOperationException ex)
        {
            return ApplicationActionOutcome.Failure(ex.Message, 409);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await notificationService.NotifyApplicationRejectedAsync(
            application.CustomerUserId,
            applicationId,
            application.ReferenceNumber!,
            ProductApplication.GetCustomerFacingRejectionReason(reasonCode),
            cancellationToken);

        await auditLogger.LogAsync(
            officerUserId, null, AuditActions.ApplicationStatusChanged, $"{application.ReferenceNumber} -> Rejected ({reasonCode})", cancellationToken);

        return ApplicationActionOutcome.Success;
    }

    public async Task<IReadOnlyList<ApplicationSummary>> GetMyApplicationsAsync(Guid customerUserId, CancellationToken cancellationToken)
    {
        var applications = await dbContext.Applications
            .Where(a => a.CustomerUserId == customerUserId)
            .ToListAsync(cancellationToken);

        await ExpireStaleDraftsAsync(applications, cancellationToken);

        var products = await dbContext.Products.ToDictionaryAsync(p => p.Code, cancellationToken);

        return applications
            .OrderByDescending(a => a.UpdatedAtUtc)
            .Select(a => new ApplicationSummary(
                a.Id,
                a.ReferenceNumber,
                a.ProductCode,
                products.TryGetValue(a.ProductCode, out var product) ? product.Name : a.ProductCode,
                a.Status,
                a.UpdatedAtUtc,
                NextActionFor(a.Status)))
            .ToList();
    }

    public async Task<ApplicationDetailResult?> GetApplicationDetailAsync(
        Guid requestingUserId, bool requesterIsOfficer, Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications
            .Include(a => a.History)
            .FirstOrDefaultAsync(a => a.Id == applicationId, cancellationToken);

        if (application is null || (!requesterIsOfficer && application.CustomerUserId != requestingUserId))
        {
            return null;
        }

        await ExpireStaleDraftsAsync([application], cancellationToken);

        var product = await FindProductAsync(application.ProductCode, cancellationToken);
        var currentDocuments = await dbContext.ApplicationDocuments
            .Where(d => d.ApplicationId == applicationId && d.IsCurrent)
            .ToListAsync(cancellationToken);

        var requiredDocumentTypes = product?.RequiredProductDocuments ?? [];
        var documents = requiredDocumentTypes
            .Select(type =>
            {
                var doc = currentDocuments.FirstOrDefault(d => d.DocumentType == type);
                return new ApplicationDocumentStatusDto(
                    type, doc?.Id, doc?.Status, doc?.RejectionReasonCode, doc?.GetCustomerFacingRejectionReason(), doc?.UploadedAtUtc);
            })
            .ToList();

        var fields = string.IsNullOrWhiteSpace(application.ExtraFieldsJson)
            ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(application.ExtraFieldsJson) ?? [];

        var snapshot = string.IsNullOrWhiteSpace(application.ProfileSnapshotJson)
            ? null
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(application.ProfileSnapshotJson);

        var history = application.History
            .OrderBy(h => h.TimestampUtc)
            .Select(h => new ApplicationHistoryEntryDto(h.FromStatus, h.ToStatus, h.TimestampUtc, h.CustomerVisibleComment, h.InternalNote))
            .ToList();

        var customerProfile = await GetProfileOrThrowAsync(application.CustomerUserId, cancellationToken);
        var customerUser = await GetUserOrThrowAsync(application.CustomerUserId);
        var assignedOfficerName = await ResolveDisplayNameAsync(application.AssignedOfficerUserId, cancellationToken);

        return new ApplicationDetailResult(
            application.Id,
            application.ReferenceNumber,
            application.CustomerUserId,
            customerProfile.FullName,
            customerUser.Email!,
            application.ProductCode,
            product?.Name ?? application.ProductCode,
            application.Status,
            application.AssignedOfficerUserId,
            assignedOfficerName,
            application.RejectionReasonCode,
            fields,
            snapshot,
            documents,
            history,
            application.CreatedAtUtc,
            application.UpdatedAtUtc,
            application.SubmittedAtUtc);
    }

    /// <summary>No Admin bypass, same as KYC: only the officer this application is currently assigned to can act on it. Returns null when the caller is allowed to proceed.</summary>
    private async Task<DocumentDecisionOutcome?> CheckAssignedToOfficerAsync(
        Guid applicationId, Guid officerUserId, CancellationToken cancellationToken)
    {
        var application = await dbContext.Applications.FindAsync([applicationId], cancellationToken);
        if (application is null)
        {
            return DocumentDecisionOutcome.Failure("Document not found.");
        }

        // BR-14: applies even to an Admin acting on their own linked customer account.
        if (IsSameUnderlyingPerson(officerUserId, application.CustomerUserId))
        {
            return DocumentDecisionOutcome.Failure("You cannot act on your own account's documents.", 403);
        }

        return application.AssignedOfficerUserId == officerUserId
            ? null
            : DocumentDecisionOutcome.Failure("This application is not assigned to you.", 403);
    }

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

        // A SubAdmin can only push an application to an Officer it personally created.
        var assigneeProfile = await dbContext.StaffProfiles.SingleOrDefaultAsync(p => p.UserId == assigneeUserId, cancellationToken);
        return assigneeProfile?.CreatedByAdminUserId == actorUserId && await userManager.IsInRoleAsync(assignee, RoleNames.Officer);
    }

    /// <summary>The user's rule: an application can't even be picked up for review until the customer's KYC is Verified. Returns null when it's fine to proceed.</summary>
    private async Task<ApplicationActionOutcome?> CheckCustomerKycVerifiedAsync(Guid customerUserId, CancellationToken cancellationToken)
    {
        var kycStatus = await kycService.GetStatusAsync(customerUserId, cancellationToken);
        return kycStatus.OverallStatus == KycOverallStatus.Verified
            ? null
            : ApplicationActionOutcome.Failure("KYC verification not completed.", 400);
    }

    private async Task<string?> ResolveDisplayNameAsync(Guid? userId, CancellationToken cancellationToken)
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

    /// <summary>
    /// BR-14: Identity enforces a unique email per account (see
    /// RequireUniqueEmail in DependencyInjection.cs), and AdminService
    /// refuses to create a staff account for an email that already has one
    /// - so the only way a staff member could be "their own" customer is
    /// the same Identity user id holding both.
    /// </summary>
    private static bool IsSameUnderlyingPerson(Guid staffUserId, Guid customerUserId) =>
        staffUserId == customerUserId;

    private async Task ExpireStaleDraftsAsync(IReadOnlyList<ProductApplication> applications, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var expiredAny = false;
        foreach (var application in applications)
        {
            if (application.IsStaleDraft(now))
            {
                application.Expire(now);
                expiredAny = true;
            }
        }

        if (expiredAny)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private static string NextActionFor(ApplicationStatus status) => status switch
    {
        ApplicationStatus.Draft => "Finish and submit your application.",
        ApplicationStatus.Submitted => "Waiting for an officer to pick up your application.",
        ApplicationStatus.UnderReview => "Your application is under review.",
        ApplicationStatus.DocumentsRequired => "Upload the requested documents and resubmit.",
        ApplicationStatus.Approved => "Your application has been approved.",
        ApplicationStatus.Rejected => "Your application was not approved.",
        ApplicationStatus.Withdrawn => "You withdrew this application.",
        ApplicationStatus.Expired => "This draft expired after 30 days of inactivity.",
        _ => string.Empty,
    };

    private static Dictionary<string, object?> BuildProfileSnapshot(CustomerProfile profile, string email) => new()
    {
        ["fullName"] = profile.FullName,
        ["email"] = email,
        ["mobileNumber"] = profile.MobileNumber,
        ["dateOfBirth"] = profile.DateOfBirth?.ToString("yyyy-MM-dd"),
        ["gender"] = profile.Gender?.ToString(),
        ["nationality"] = profile.Nationality,
        ["currentAddress"] = profile.CurrentAddress is null
            ? null
            : new Dictionary<string, object?>
            {
                ["street"] = profile.CurrentAddress.Street,
                ["city"] = profile.CurrentAddress.City,
                ["state"] = profile.CurrentAddress.State,
                ["postalCode"] = profile.CurrentAddress.PostalCode,
                ["country"] = profile.CurrentAddress.Country,
            },
        ["employmentType"] = profile.Employment?.ToString(),
        ["employerName"] = profile.EmployerName,
        ["annualIncome"] = profile.AnnualIncome,
        ["govIdMasked"] = profile.GovIdMasked,
    };

    private static int Age(DateOnly dateOfBirth)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var age = today.Year - dateOfBirth.Year;
        if (today < dateOfBirth.AddYears(age))
        {
            age--;
        }

        return age;
    }

    private static string ExtensionFor(byte[] header) =>
        header[0] switch
        {
            0x25 => "pdf",
            0xFF => "jpg",
            _ => "png",
        };

    private async Task<Product?> FindProductAsync(string productCode, CancellationToken cancellationToken) =>
        await dbContext.Products.SingleOrDefaultAsync(p => p.Code == productCode.ToUpperInvariant() && p.IsActive, cancellationToken);

    private async Task<ApplicationUser> GetUserOrThrowAsync(Guid userId) =>
        await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"No Identity user found for {userId}.");

    private async Task<CustomerProfile> GetProfileOrThrowAsync(Guid userId, CancellationToken cancellationToken) =>
        await dbContext.CustomerProfiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw new InvalidOperationException($"No CustomerProfile found for user {userId}.");

    private static ProductSummary ToSummary(Product product) => new(
        product.Code, product.Name, product.Category.ToString(), product.Description,
        product.Features, product.RequiredProductDocuments.Select(d => d.ToString()).ToList());

    private static ProductDetailResult ToDetail(Product product) => new(
        product.Code, product.Name, product.Category.ToString(), product.Description,
        product.Features, product.RequiredProductDocuments.Select(d => d.ToString()).ToList(),
        product.MinAge, product.MaxAge, product.MinAnnualIncome, product.RequiresEmployment,
        ProductFieldCatalog.FieldsFor(product.Code));
}
