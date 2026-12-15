using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WealthBank.Application.Abstractions;

namespace WealthBank.Api.Controllers;

/// <summary>
/// Staff-only customer search. Scoped server-side per ICustomerDirectoryService's
/// rule: Main Admin searches everyone, everyone else only finds customers they
/// (or, for a SubAdmin, the staff they created) currently have a live
/// assignment link to.
/// </summary>
[ApiController]
[Route("api/customers")]
[Authorize(Roles = RoleNames.Officer + "," + RoleNames.Agent + "," + RoleNames.Admin + "," + RoleNames.SubAdmin)]
public sealed class CustomersController(ICustomerDirectoryService customerDirectoryService) : ControllerBase
{
    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] string? q, CancellationToken cancellationToken)
    {
        var results = await customerDirectoryService.SearchAsync(CurrentUserId, CurrentRole, q, cancellationToken);
        return Ok(results.Select(r => new
        {
            customerUserId = r.CustomerUserId,
            fullName = r.FullName,
            email = r.Email,
            kycOverallStatus = r.KycOverallStatus,
        }));
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);

    // A user has exactly one of these roles (see RoleNames's doc comment), so the first match is the only one.
    private string CurrentRole => new[] { RoleNames.Admin, RoleNames.SubAdmin, RoleNames.Officer, RoleNames.Agent }
        .First(role => User.IsInRole(role));
}
