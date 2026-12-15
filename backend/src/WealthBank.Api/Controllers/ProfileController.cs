using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Profile;

namespace WealthBank.Api.Controllers;

/// <summary>
/// PROF-01..06, PROF-08. [Authorize] on the whole controller, no role
/// restriction - every authenticated customer manages exactly one profile,
/// their own, identified from the JWT's own claims, never from a route
/// parameter (so there's no "?userId=someone-else" to even try).
/// </summary>
[ApiController]
[Route("api/profile")]
[Authorize]
public sealed class ProfileController(
    IProfileService profileService,
    IValidator<UpdateProfileRequest> updateProfileValidator) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var profile = await profileService.GetProfileAsync(CurrentUserId, cancellationToken);
        return Ok(profile);
    }

    [HttpPut]
    public async Task<IActionResult> Update(
        [FromBody] UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        var validation = await updateProfileValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await profileService.UpdateProfileAsync(CurrentUserId, request, cancellationToken);
        if (!outcome.Succeeded)
        {
            foreach (var error in outcome.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return ValidationProblem(ModelState);
        }

        var profile = await profileService.GetProfileAsync(CurrentUserId, cancellationToken);
        return Ok(profile);
    }

    /// <summary>PROF-06.</summary>
    [HttpGet("onboarding-status")]
    public async Task<IActionResult> OnboardingStatus(CancellationToken cancellationToken)
    {
        var status = await profileService.GetOnboardingStatusAsync(CurrentUserId, cancellationToken);
        return Ok(status);
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}
