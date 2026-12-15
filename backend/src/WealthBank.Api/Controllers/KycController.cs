using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WealthBank.Api.RateLimiting;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Kyc;
using WealthBank.Domain.Entities;

namespace WealthBank.Api.Controllers;

/// <summary>KYC-01..08.</summary>
[ApiController]
[Route("api/kyc")]
[Authorize]
public sealed class KycController(
    IKycService kycService,
    IValidator<RejectDocumentRequest> rejectValidator,
    IValidator<AssignKycRequest> assignValidator,
    IValidator<DecideKycAccessRequest> decideValidator) : ControllerBase
{
    private const string KycReviewerRoles = RoleNames.Officer + "," + RoleNames.Admin + "," + RoleNames.SubAdmin;
    private const string AdminOrSubAdmin = RoleNames.Admin + "," + RoleNames.SubAdmin;

    /// <summary>The caller's own KYC status - no raw rejection reason codes, only the customer-safe message (see KycDocument.GetCustomerFacingRejectionReason).</summary>
    [HttpGet("status")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> GetMyStatus(CancellationToken cancellationToken)
    {
        var status = await kycService.GetStatusAsync(CurrentUserId, cancellationToken);
        return Ok(ToCustomerResponse(status));
    }

    /// <summary>KYC-01: multipart upload of one of the four required documents. Re-uploading a type replaces the active one (old version kept for audit, FILE-04).</summary>
    [HttpPost("documents/{documentType}")]
    [Authorize(Roles = RoleNames.Customer)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [EnableRateLimiting(RateLimitingExtensions.UploadPolicy)]
    public async Task<IActionResult> UploadDocument(
        string documentType, [FromForm] IFormFile file, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<KycDocumentType>(documentType, ignoreCase: true, out var parsedType))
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
        var outcome = await kycService.UploadDocumentAsync(
            CurrentUserId, parsedType, stream, file.ContentType, file.Length, cancellationToken);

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

    /// <summary>FILE-03. Works for the document's own owner, or any officer/admin reviewing it.</summary>
    [HttpGet("documents/{documentId:guid}/download-url")]
    public async Task<IActionResult> GetDownloadUrl(Guid documentId, CancellationToken cancellationToken)
    {
        var isOfficer = User.IsInRole(RoleNames.Officer) || User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.SubAdmin);
        var result = await kycService.GetDocumentDownloadUrlAsync(CurrentUserId, isOfficer, documentId, cancellationToken);

        if (!result.Succeeded)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: result.Error);
        }

        return Ok(new { url = result.Url });
    }

    /// <summary>KYC-07: the open-pool queue, enriched with assignment info so the frontend can tell a claimed case from an open one, and which cases the caller can act on right now.</summary>
    [HttpGet("queue")]
    [Authorize(Roles = KycReviewerRoles)]
    public async Task<IActionResult> GetQueue(CancellationToken cancellationToken)
    {
        var queue = await kycService.GetQueueAsync(CurrentUserId, cancellationToken);
        return Ok(queue.Select(e => new
        {
            customerUserId = e.CustomerUserId,
            fullName = e.FullName,
            email = e.Email,
            overallStatus = e.OverallStatus.ToString(),
            oldestPendingAtUtc = e.OldestPendingAtUtc,
            assignedToUserId = e.AssignedToUserId,
            assignedToName = e.AssignedToName,
            isAssignedToMe = e.AssignedToUserId == CurrentUserId,
            hasMyPendingRequest = e.HasMyPendingRequest,
        }));
    }

    /// <summary>An officer reviewing one specific customer - the full detail, including raw reason codes (never shown to the customer themselves).</summary>
    [HttpGet("customers/{customerUserId:guid}/status")]
    [Authorize(Roles = KycReviewerRoles)]
    public async Task<IActionResult> GetCustomerStatus(Guid customerUserId, CancellationToken cancellationToken)
    {
        var status = await kycService.GetStatusAsync(customerUserId, cancellationToken);
        return Ok(ToOfficerResponse(status, CurrentUserId));
    }

    /// <summary>Who the caller is allowed to push a case to directly - Main Admin sees every Officer/SubAdmin, a SubAdmin sees only the Officers it created.</summary>
    [HttpGet("assignable-staff")]
    [Authorize(Roles = AdminOrSubAdmin)]
    public async Task<IActionResult> GetAssignableStaff(CancellationToken cancellationToken)
    {
        var staff = await kycService.GetAssignableStaffAsync(CurrentUserId, IsMainAdmin, cancellationToken);
        return Ok(staff);
    }

    /// <summary>The "push" path: assign (or re-assign) a case directly, including to the caller themself.</summary>
    [HttpPost("customers/{customerUserId:guid}/assign")]
    [Authorize(Roles = AdminOrSubAdmin)]
    public async Task<IActionResult> AssignCase(
        Guid customerUserId, [FromBody] AssignKycRequest request, CancellationToken cancellationToken)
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

        var outcome = await kycService.AssignAsync(CurrentUserId, IsMainAdmin, customerUserId, request.AssigneeUserId, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>The "pull" path: an Officer asks to be assigned one specific open-pool case - routed to whoever created them.</summary>
    [HttpPost("customers/{customerUserId:guid}/request-access")]
    [Authorize(Roles = RoleNames.Officer)]
    public async Task<IActionResult> RequestAccess(Guid customerUserId, CancellationToken cancellationToken)
    {
        var outcome = await kycService.RequestAccessAsync(CurrentUserId, customerUserId, cancellationToken);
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
        var requests = await kycService.GetAccessRequestsAsync(CurrentUserId, cancellationToken);
        return Ok(requests);
    }

    [HttpPost("access-requests/{requestId:guid}/decide")]
    [Authorize(Roles = AdminOrSubAdmin)]
    public async Task<IActionResult> DecideAccessRequest(
        Guid requestId, [FromBody] DecideKycAccessRequest request, CancellationToken cancellationToken)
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

        var outcome = await kycService.DecideAccessRequestAsync(CurrentUserId, requestId, request.Approve, request.Note, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    [HttpPost("documents/{documentId:guid}/verify")]
    [Authorize(Roles = KycReviewerRoles)]
    public async Task<IActionResult> VerifyDocument(Guid documentId, CancellationToken cancellationToken)
    {
        var outcome = await kycService.VerifyDocumentAsync(CurrentUserId, documentId, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    [HttpPost("documents/{documentId:guid}/reject")]
    [Authorize(Roles = KycReviewerRoles)]
    public async Task<IActionResult> RejectDocument(
        Guid documentId, [FromBody] RejectDocumentRequest request, CancellationToken cancellationToken)
    {
        var validation = await rejectValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var reasonCode = Enum.Parse<DocumentRejectionReasonCode>(request.ReasonCode, ignoreCase: true);
        var outcome = await kycService.RejectDocumentAsync(CurrentUserId, documentId, reasonCode, request.Comment, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    private bool IsMainAdmin => User.IsInRole(RoleNames.Admin);

    private static object ToCustomerResponse(KycStatusResult status) => new
    {
        customerUserId = status.CustomerUserId,
        overallStatus = status.OverallStatus.ToString(),
        documents = status.Documents.Select(d => new
        {
            documentType = d.DocumentType.ToString(),
            documentId = d.DocumentId,
            status = d.Status?.ToString(),
            rejectionReason = d.CustomerFacingRejectionReason,
            uploadedAtUtc = d.UploadedAtUtc,
        }),
    };

    private static object ToOfficerResponse(KycStatusResult status, Guid currentUserId) => new
    {
        customerUserId = status.CustomerUserId,
        fullName = status.FullName,
        email = status.Email,
        overallStatus = status.OverallStatus.ToString(),
        assignedToUserId = status.AssignedToUserId,
        assignedToName = status.AssignedToName,
        isAssignedToMe = status.AssignedToUserId == currentUserId,
        documents = status.Documents.Select(d => new
        {
            documentType = d.DocumentType.ToString(),
            documentId = d.DocumentId,
            status = d.Status?.ToString(),
            rejectionReasonCode = d.RejectionReasonCode?.ToString(),
            rejectionReason = d.CustomerFacingRejectionReason,
            uploadedAtUtc = d.UploadedAtUtc,
        }),
    };
}
