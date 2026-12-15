using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WealthBank.Api.RateLimiting;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.AiAssistant;

namespace WealthBank.Api.Controllers;

/// <summary>AI-01..04, AI-07, AI-08. Agent/Admin/SubAdmin/Officer only - this is the staff-facing ticket side panel, never customer-facing.</summary>
[ApiController]
[Route("api/tickets/{ticketId:guid}/ai")]
[Authorize(Roles = RoleNames.Agent + "," + RoleNames.Admin + "," + RoleNames.SubAdmin + "," + RoleNames.Officer)]
[EnableRateLimiting(RateLimitingExtensions.AiPolicy)]
public sealed class AiAssistantController(
    IAiAssistantService aiAssistantService,
    IValidator<GetReplyRequest> getReplyValidator,
    IValidator<SubmitFeedbackRequest> submitFeedbackValidator) : ControllerBase
{
    /// <summary>AI-01/02/04. ?refresh=true skips the cache (AI-05/07 note this still costs nothing extra if nothing changed, since the cache key is the input hash).</summary>
    [HttpGet("insights")]
    public async Task<IActionResult> GetInsights(Guid ticketId, [FromQuery] bool refresh, CancellationToken cancellationToken)
    {
        var outcome = await aiAssistantService.GetInsightsAsync(CurrentUserId, ticketId, refresh, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        var insights = outcome.Insights!;
        return Ok(new
        {
            insightId = insights.InsightId,
            summary = insights.Summary,
            overallSentiment = insights.OverallSentiment.ToString(),
            urgency = insights.Urgency.ToString(),
            sentimentTrend = insights.SentimentTrend.Select(p => new { atUtc = p.AtUtc, label = p.Label.ToString(), score = p.Score }),
            nextBestActions = insights.NextBestActions.Select(a => new { type = a.Type.ToString(), rationale = a.Rationale }),
            fromCache = insights.FromCache,
        });
    }

    /// <summary>AI-03.</summary>
    [HttpPost("reply")]
    public async Task<IActionResult> GetSuggestedReply(Guid ticketId, [FromBody] GetReplyRequest request, CancellationToken cancellationToken)
    {
        var validation = await getReplyValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var tone = Enum.Parse<ReplyTone>(request.Tone, ignoreCase: true);
        var outcome = await aiAssistantService.GetSuggestedReplyAsync(CurrentUserId, ticketId, tone, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return Ok(new
        {
            insightId = outcome.Reply!.InsightId,
            draft = outcome.Reply.Draft,
            usedFacts = outcome.Reply.UsedFacts,
        });
    }

    /// <summary>AI-08.</summary>
    [HttpPost("insights/{insightId:guid}/feedback")]
    public async Task<IActionResult> SubmitFeedback(
        Guid ticketId, Guid insightId, [FromBody] SubmitFeedbackRequest request, CancellationToken cancellationToken)
    {
        var validation = await submitFeedbackValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await aiAssistantService.SubmitFeedbackAsync(CurrentUserId, insightId, request.IsHelpful, request.Comment, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}
