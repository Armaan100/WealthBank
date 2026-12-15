using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WealthBank.Api.RateLimiting;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Applications;
using WealthBank.Application.Features.Kyc;
using WealthBank.Domain.Entities;

namespace WealthBank.Api.Controllers;

/// <summary>APP-03..09, DOC-01..03, BO-01..09. The customer-facing application wizard and the officer's back-office review of it.</summary>
[ApiController]
[Route("api/applications")]
[Authorize]
public sealed class ApplicationsController(
    IApplicationService applicationService,
    IValidator<StartApplicationRequest> startValidator,
    IValidator<RequestDocumentsRequest> requestDocumentsValidator,
    IValidator<RejectDocumentRequest> rejectDocumentValidator,
    IValidator<RejectApplicationRequest> rejectApplicationValidator,
    IValidator<AssignApplicationRequest> assignValidator,
    IValidator<DecideApplicationAccessRequest> decideValidator) : ControllerBase
{
    private const string ApplicationReviewerRoles = RoleNames.Officer + "," + RoleNames.Admin + "," + RoleNames.SubAdmin;
    private const string AdminOrSubAdmin = RoleNames.Admin + "," + RoleNames.SubAdmin;

    /// <summary>APP-09.</summary>
    [HttpGet]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> GetMyApplications(CancellationToken cancellationToken)
    {
        var applications = await applicationService.GetMyApplicationsAsync(CurrentUserId, cancellationToken);
        return Ok(applications.Select(a => new
        {
            id = a.Id,
            referenceNumber = a.ReferenceNumber,
            productCode = a.ProductCode,
            productName = a.ProductName,
            status = a.Status.ToString(),
            updatedAtUtc = a.UpdatedAtUtc,
            nextAction = a.NextAction,
        }));
    }

    /// <summary>TRK-01. Same underlying data for the application's own customer and for an officer/admin (BO-03) - this layer decides what each audience is shown, same split as KycController's customer/officer responses.</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetDetail(Guid id, CancellationToken cancellationToken)
    {
        var isOfficer = User.IsInRole(RoleNames.Officer) || User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.SubAdmin);
        var detail = await applicationService.GetApplicationDetailAsync(CurrentUserId, isOfficer, id, cancellationToken);
        if (detail is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Application not found.");
        }

        return Ok(isOfficer ? ToOfficerDetailResponse(detail, CurrentUserId) : ToCustomerDetailResponse(detail));
    }

    /// <summary>BO-01: the officer work queue. ?status=, ?productCode=, ?assignedToMe=true filter it.</summary>
    [HttpGet("queue")]
    [Authorize(Roles = ApplicationReviewerRoles)]
    public async Task<IActionResult> GetQueue(
        [FromQuery] string? status, [FromQuery] string? productCode, [FromQuery] bool assignedToMe, CancellationToken cancellationToken)
    {
        ApplicationStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ApplicationStatus>(status, ignoreCase: true, out var parsed))
            {
                ModelState.AddModelError(nameof(status), "Unknown status.");
                return ValidationProblem(ModelState);
            }

            parsedStatus = parsed;
        }

        var queue = await applicationService.GetQueueAsync(
            CurrentUserId, new ApplicationQueueFilter(parsedStatus, productCode, assignedToMe), cancellationToken);

        return Ok(queue.Select(e => new
        {
            id = e.Id,
            referenceNumber = e.ReferenceNumber,
            productCode = e.ProductCode,
            productName = e.ProductName,
            status = e.Status.ToString(),
            customerUserId = e.CustomerUserId,
            customerFullName = e.CustomerFullName,
            assignedOfficerUserId = e.AssignedOfficerUserId,
            assignedOfficerName = e.AssignedOfficerName,
            isAssignedToMe = e.AssignedOfficerUserId == CurrentUserId,
            hasMyPendingRequest = e.HasMyPendingRequest,
            kycVerified = e.KycVerified,
            waitingSinceUtc = e.WaitingSinceUtc,
            waitingHours = Math.Round(e.WaitingHours, 1),
            isOverSla = e.IsOverSla,
        }));
    }

    /// <summary>Who the caller is allowed to push an application to directly - Main Admin sees every Officer/SubAdmin, a SubAdmin sees only the Officers it created.</summary>
    [HttpGet("assignable-staff")]
    [Authorize(Roles = AdminOrSubAdmin)]
    public async Task<IActionResult> GetAssignableStaff(CancellationToken cancellationToken)
    {
        var staff = await applicationService.GetAssignableStaffAsync(CurrentUserId, IsMainAdmin, cancellationToken);
        return Ok(staff);
    }

    /// <summary>The "push" path: assign (or re-assign) an application directly, including to the caller themself.</summary>
    [HttpPost("{id:guid}/assign")]
    [Authorize(Roles = AdminOrSubAdmin)]
    public async Task<IActionResult> AssignCase(Guid id, [FromBody] AssignApplicationRequest request, CancellationToken cancellationToken)
    {
        var validation = await assignValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await applicationService.AssignAsync(CurrentUserId, IsMainAdmin, id, request.AssigneeUserId, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>The "pull" path: an Officer asks to be assigned one specific open-pool application - routed to whoever created them.</summary>
    [HttpPost("{id:guid}/request-access")]
    [Authorize(Roles = RoleNames.Officer)]
    public async Task<IActionResult> RequestAccess(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await applicationService.RequestAccessAsync(CurrentUserId, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>Every access request ever routed to the caller (pending and decided), newest first - visible only to Admin/SubAdmin.</summary>
    [HttpGet("access-requests")]
    [Authorize(Roles = AdminOrSubAdmin)]
    public async Task<IActionResult> GetAccessRequests(CancellationToken cancellationToken)
    {
        var requests = await applicationService.GetAccessRequestsAsync(CurrentUserId, cancellationToken);
        return Ok(requests);
    }

    [HttpPost("access-requests/{requestId:guid}/decide")]
    [Authorize(Roles = AdminOrSubAdmin)]
    public async Task<IActionResult> DecideAccessRequest(
        Guid requestId, [FromBody] DecideApplicationAccessRequest request, CancellationToken cancellationToken)
    {
        var validation = await decideValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await applicationService.DecideAccessRequestAsync(CurrentUserId, requestId, request.Approve, request.Note, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>APP-03 step 1: starts a new Draft, or resumes the customer's existing one for this product (APP-04).</summary>
    [HttpPost("start")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> Start([FromBody] StartApplicationRequest request, CancellationToken cancellationToken)
    {
        var validation = await startValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await applicationService.StartOrResumeDraftAsync(CurrentUserId, request.ProductCode, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return Ok(new { id = outcome.ApplicationId });
    }

    /// <summary>APP-04: autosave.</summary>
    [HttpPut("{id:guid}/draft")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> SaveDraft(Guid id, [FromBody] SaveDraftRequest request, CancellationToken cancellationToken)
    {
        var outcome = await applicationService.SaveDraftAsync(CurrentUserId, id, request.Fields ?? new Dictionary<string, string>(), cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>DOC-01.</summary>
    [HttpPost("{id:guid}/documents/{documentType}")]
    [Authorize(Roles = RoleNames.Customer)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [EnableRateLimiting(RateLimitingExtensions.UploadPolicy)]
    public async Task<IActionResult> UploadDocument(
        Guid id, string documentType, [FromForm] IFormFile file, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ProductDocumentType>(documentType, ignoreCase: true, out var parsedType))
        {
            ModelState.AddModelError(string.Empty, "Unknown document type.");
            return ValidationProblem(ModelState);
        }

        if (file.Length == 0)
        {
            ModelState.AddModelError(string.Empty, "No file was uploaded.");
            return ValidationProblem(ModelState);
        }

        await using var stream = file.OpenReadStream();
        var outcome = await applicationService.UploadProductDocumentAsync(
            CurrentUserId, id, parsedType, stream, file.ContentType, file.Length, cancellationToken);

        if (!outcome.Succeeded)
        {
            foreach (var error in outcome.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return ValidationProblem(ModelState);
        }

        return Ok(new { documentId = outcome.DocumentId });
    }

    /// <summary>DOC-03.</summary>
    [HttpDelete("{id:guid}/documents/{documentId:guid}")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> DeleteDocument(Guid id, Guid documentId, CancellationToken cancellationToken)
    {
        var outcome = await applicationService.DeleteProductDocumentAsync(CurrentUserId, id, documentId, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>FILE-03. Works for the application's own customer, or any officer/admin.</summary>
    [HttpGet("{id:guid}/documents/{documentId:guid}/download-url")]
    public async Task<IActionResult> GetDownloadUrl(Guid id, Guid documentId, CancellationToken cancellationToken)
    {
        var isOfficer = User.IsInRole(RoleNames.Officer) || User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.SubAdmin);
        var result = await applicationService.GetDocumentDownloadUrlAsync(CurrentUserId, isOfficer, documentId, cancellationToken);

        if (!result.Succeeded)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: result.Error);
        }

        return Ok(new { url = result.Url });
    }

    /// <summary>APP-03's last step.</summary>
    [HttpPost("{id:guid}/submit")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> Submit(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await applicationService.SubmitApplicationAsync(CurrentUserId, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>APP-08.</summary>
    [HttpPost("{id:guid}/withdraw")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> Withdraw(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await applicationService.WithdrawApplicationAsync(CurrentUserId, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>§5.1: DocumentsRequired --> UnderReview, once the customer has re-uploaded what was asked for.</summary>
    [HttpPost("{id:guid}/resubmit")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> Resubmit(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await applicationService.ResubmitAsync(CurrentUserId, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>BO-04, for a product document (the KYC equivalent lives on KycController).</summary>
    [HttpPost("{id:guid}/documents/{documentId:guid}/verify")]
    [Authorize(Roles = ApplicationReviewerRoles)]
    public async Task<IActionResult> VerifyDocument(Guid id, Guid documentId, CancellationToken cancellationToken)
    {
        var outcome = await applicationService.VerifyProductDocumentAsync(CurrentUserId, documentId, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>BO-04.</summary>
    [HttpPost("{id:guid}/documents/{documentId:guid}/reject")]
    [Authorize(Roles = ApplicationReviewerRoles)]
    public async Task<IActionResult> RejectDocument(
        Guid id, Guid documentId, [FromBody] RejectDocumentRequest request, CancellationToken cancellationToken)
    {
        var validation = await rejectDocumentValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var reasonCode = Enum.Parse<DocumentRejectionReasonCode>(request.ReasonCode, ignoreCase: true);
        var outcome = await applicationService.RejectProductDocumentAsync(CurrentUserId, documentId, reasonCode, request.Comment, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>BO-05.</summary>
    [HttpPost("{id:guid}/request-documents")]
    [Authorize(Roles = ApplicationReviewerRoles)]
    public async Task<IActionResult> RequestDocuments(Guid id, [FromBody] RequestDocumentsRequest request, CancellationToken cancellationToken)
    {
        var validation = await requestDocumentsValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await applicationService.RequestDocumentsAsync(CurrentUserId, id, request.Comment, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>BO-06.</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = ApplicationReviewerRoles)]
    public async Task<IActionResult> Approve(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await applicationService.ApproveApplicationAsync(CurrentUserId, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>BO-06.</summary>
    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = ApplicationReviewerRoles)]
    public async Task<IActionResult> RejectApplication(Guid id, [FromBody] RejectApplicationRequest request, CancellationToken cancellationToken)
    {
        var validation = await rejectApplicationValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var reasonCode = Enum.Parse<ApplicationRejectionReasonCode>(request.ReasonCode, ignoreCase: true);
        var outcome = await applicationService.RejectApplicationAsync(CurrentUserId, id, reasonCode, request.InternalNote, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    private bool IsMainAdmin => User.IsInRole(RoleNames.Admin);

    private static object ToCustomerDetailResponse(ApplicationDetailResult detail) => new
    {
        id = detail.Id,
        referenceNumber = detail.ReferenceNumber,
        productCode = detail.ProductCode,
        productName = detail.ProductName,
        status = detail.Status.ToString(),
        fields = detail.ExtraFields,
        profileSnapshot = detail.ProfileSnapshot,
        documents = detail.Documents.Select(d => new
        {
            documentType = d.DocumentType.ToString(),
            documentId = d.DocumentId,
            status = d.Status?.ToString(),
            rejectionReason = d.CustomerFacingRejectionReason,
            uploadedAtUtc = d.UploadedAtUtc,
        }),
        // TRK-04: no raw reason codes, no internal notes - ever.
        history = detail.History.Select(h => new
        {
            fromStatus = h.FromStatus?.ToString(),
            toStatus = h.ToStatus.ToString(),
            timestampUtc = h.TimestampUtc,
            comment = h.CustomerVisibleComment,
        }),
        createdAtUtc = detail.CreatedAtUtc,
        updatedAtUtc = detail.UpdatedAtUtc,
        submittedAtUtc = detail.SubmittedAtUtc,
    };

    private static object ToOfficerDetailResponse(ApplicationDetailResult detail, Guid currentUserId) => new
    {
        id = detail.Id,
        referenceNumber = detail.ReferenceNumber,
        customerUserId = detail.CustomerUserId,
        customerFullName = detail.CustomerFullName,
        customerEmail = detail.CustomerEmail,
        productCode = detail.ProductCode,
        productName = detail.ProductName,
        status = detail.Status.ToString(),
        assignedOfficerUserId = detail.AssignedOfficerUserId,
        assignedOfficerName = detail.AssignedOfficerName,
        isAssignedToMe = detail.AssignedOfficerUserId == currentUserId,
        rejectionReasonCode = detail.RejectionReasonCode?.ToString(),
        fields = detail.ExtraFields,
        profileSnapshot = detail.ProfileSnapshot,
        documents = detail.Documents.Select(d => new
        {
            documentType = d.DocumentType.ToString(),
            documentId = d.DocumentId,
            status = d.Status?.ToString(),
            rejectionReasonCode = d.RejectionReasonCode?.ToString(),
            rejectionReason = d.CustomerFacingRejectionReason,
            uploadedAtUtc = d.UploadedAtUtc,
        }),
        history = detail.History.Select(h => new
        {
            fromStatus = h.FromStatus?.ToString(),
            toStatus = h.ToStatus.ToString(),
            timestampUtc = h.TimestampUtc,
            comment = h.CustomerVisibleComment,
            internalNote = h.InternalNote,
        }),
        createdAtUtc = detail.CreatedAtUtc,
        updatedAtUtc = detail.UpdatedAtUtc,
        submittedAtUtc = detail.SubmittedAtUtc,
    };
}
