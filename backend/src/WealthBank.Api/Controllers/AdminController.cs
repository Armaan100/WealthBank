using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Admin;

namespace WealthBank.Api.Controllers;

/// <summary>
/// ADM-01, ADM-02 (non-AI metrics), ADM-03. Admin and SubAdmin both reach every
/// endpoint here - IAdminService itself enforces the SubAdmin scoping (only staff
/// it created, and only dashboard/audit data tied to that staff). See
/// IAdminService's doc comment for the full hierarchy.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = $"{RoleNames.Admin},{RoleNames.SubAdmin}")]
public sealed class AdminController(IAdminService adminService, IValidator<CreateStaffUserRequest> createStaffValidator) : ControllerBase
{
    /// <summary>ADM-01.</summary>
    [HttpPost("staff")]
    public async Task<IActionResult> CreateStaffUser([FromBody] CreateStaffUserRequest request, CancellationToken cancellationToken)
    {
        var validation = await createStaffValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await adminService.CreateStaffUserAsync(CurrentUserId, IsMainAdmin, request.FullName, request.Email, request.Role, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return Ok(new { id = outcome.UserId });
    }

    [HttpGet("staff")]
    public async Task<IActionResult> GetStaffUsers(CancellationToken cancellationToken)
    {
        var staff = await adminService.GetStaffUsersAsync(CurrentUserId, IsMainAdmin, cancellationToken);
        return Ok(staff.Select(s => new
        {
            id = s.Id,
            fullName = s.FullName,
            email = s.Email,
            role = s.Role,
            isLockedOut = s.IsLockedOut,
            createdAtUtc = s.CreatedAtUtc,
        }));
    }

    [HttpPost("staff/{id:guid}/deactivate")]
    public async Task<IActionResult> DeactivateStaffUser(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await adminService.DeactivateStaffUserAsync(CurrentUserId, IsMainAdmin, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    [HttpPost("staff/{id:guid}/reactivate")]
    public async Task<IActionResult> ReactivateStaffUser(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await adminService.ReactivateStaffUserAsync(CurrentUserId, IsMainAdmin, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>ADM-02.</summary>
    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken)
    {
        var metrics = await adminService.GetDashboardMetricsAsync(CurrentUserId, IsMainAdmin, cancellationToken);
        return Ok(new
        {
            applicationsByStatus = metrics.ApplicationsByStatus.Select(e => new { status = e.Status.ToString(), count = e.Count }),
            applicationsByProduct = metrics.ApplicationsByProduct.Select(e => new { productCode = e.ProductCode, productName = e.ProductName, count = e.Count }),
            averageDecisionTimeHours = metrics.AverageDecisionTimeHours,
            slaBreachCount = metrics.SlaBreachCount,
            openTicketCount = metrics.OpenTicketCount,
        });
    }

    /// <summary>ADM-03.</summary>
    [HttpGet("audit-log")]
    public async Task<IActionResult> GetAuditLog(
        [FromQuery] string? action, [FromQuery] Guid? actorUserId, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        CancellationToken cancellationToken)
    {
        var entries = await adminService.GetAuditLogAsync(new AuditLogFilter(action, actorUserId, from, to), CurrentUserId, IsMainAdmin, cancellationToken);
        return Ok(entries.Select(e => new
        {
            id = e.Id,
            actorUserId = e.ActorUserId,
            actorEmail = e.ActorEmail,
            action = e.Action,
            details = e.Details,
            ipAddress = e.IpAddress,
            createdAtUtc = e.CreatedAtUtc,
        }));
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    private bool IsMainAdmin => User.IsInRole(RoleNames.Admin);
}
