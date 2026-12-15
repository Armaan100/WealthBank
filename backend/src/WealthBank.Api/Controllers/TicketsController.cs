using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WealthBank.Application.Abstractions;
using WealthBank.Application.Features.Tickets;
using WealthBank.Domain.Entities;

namespace WealthBank.Api.Controllers;

/// <summary>TKT-01..07. The customer-facing ticket flow and the agent's queue/reply/resolve actions.</summary>
[ApiController]
[Route("api/tickets")]
[Authorize]
public sealed class TicketsController(
    ITicketService ticketService,
    IValidator<RaiseTicketRequest> raiseValidator,
    IValidator<AddMessageRequest> addMessageValidator,
    IValidator<SetPriorityRequest> setPriorityValidator) : ControllerBase
{
    /// <summary>Officers get the same queue/reply/resolve capability Agents have, so a KYC-rejection follow-up routed to them can be worked the same way.</summary>
    private const string TicketStaffRoles = RoleNames.Agent + "," + RoleNames.Admin + "," + RoleNames.SubAdmin + "," + RoleNames.Officer;

    /// <summary>TKT-01.</summary>
    [HttpPost]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> Raise([FromBody] RaiseTicketRequest request, CancellationToken cancellationToken)
    {
        var validation = await raiseValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var category = Enum.Parse<TicketCategory>(request.Category, ignoreCase: true);
        var outcome = await ticketService.RaiseTicketAsync(
            CurrentUserId, category, request.Subject, request.Description, request.LinkedApplicationId, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return Ok(new { id = outcome.TicketId });
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> GetMyTickets(CancellationToken cancellationToken)
    {
        var tickets = await ticketService.GetMyTicketsAsync(CurrentUserId, cancellationToken);
        return Ok(tickets.Select(t => new
        {
            id = t.Id,
            subject = t.Subject,
            category = t.Category.ToString(),
            status = t.Status.ToString(),
            priority = t.Priority.ToString(),
            createdAtUtc = t.CreatedAtUtc,
            updatedAtUtc = t.UpdatedAtUtc,
        }));
    }

    /// <summary>TKT-04: the agent queue. ?status=, ?priority=, ?category=, ?assignedToMe=true filter it.</summary>
    [HttpGet("queue")]
    [Authorize(Roles = TicketStaffRoles)]
    public async Task<IActionResult> GetQueue(
        [FromQuery] string? status, [FromQuery] string? priority, [FromQuery] string? category, [FromQuery] bool assignedToMe,
        CancellationToken cancellationToken)
    {
        if (!TryParseEnum<TicketStatus>(status, nameof(status), out var parsedStatus, out var statusError))
        {
            return statusError!;
        }

        if (!TryParseEnum<TicketPriority>(priority, nameof(priority), out var parsedPriority, out var priorityError))
        {
            return priorityError!;
        }

        if (!TryParseEnum<TicketCategory>(category, nameof(category), out var parsedCategory, out var categoryError))
        {
            return categoryError!;
        }

        var queue = await ticketService.GetQueueAsync(
            CurrentUserId, new TicketQueueFilter(parsedStatus, parsedPriority, parsedCategory, assignedToMe), cancellationToken);

        return Ok(queue.Select(t => new
        {
            id = t.Id,
            subject = t.Subject,
            category = t.Category.ToString(),
            status = t.Status.ToString(),
            priority = t.Priority.ToString(),
            customerUserId = t.CustomerUserId,
            customerFullName = t.CustomerFullName,
            assignedAgentUserId = t.AssignedAgentUserId,
            updatedAtUtc = t.UpdatedAtUtc,
        }));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetDetail(Guid id, CancellationToken cancellationToken)
    {
        var isStaff = User.IsInRole(RoleNames.Agent) || User.IsInRole(RoleNames.Admin)
            || User.IsInRole(RoleNames.SubAdmin) || User.IsInRole(RoleNames.Officer);
        var detail = await ticketService.GetTicketDetailAsync(CurrentUserId, isStaff, id, cancellationToken);
        if (detail is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Ticket not found.");
        }

        return Ok(new
        {
            id = detail.Id,
            category = detail.Category.ToString(),
            subject = detail.Subject,
            status = detail.Status.ToString(),
            priority = detail.Priority.ToString(),
            assignedAgentUserId = detail.AssignedAgentUserId,
            linkedApplication = detail.LinkedApplication is null
                ? null
                : new
                {
                    id = detail.LinkedApplication.Id,
                    referenceNumber = detail.LinkedApplication.ReferenceNumber,
                    productName = detail.LinkedApplication.ProductName,
                    status = detail.LinkedApplication.Status.ToString(),
                },
            customer = new { fullName = detail.CustomerContext.FullName, email = detail.CustomerContext.Email },
            messages = detail.Messages.Select(m => new
            {
                id = m.Id,
                senderName = m.SenderName,
                isFromCustomer = m.IsFromCustomer,
                isInternalNote = m.IsInternalNote,
                body = m.Body,
                createdAtUtc = m.CreatedAtUtc,
            }),
            createdAtUtc = detail.CreatedAtUtc,
            updatedAtUtc = detail.UpdatedAtUtc,
            resolvedAtUtc = detail.ResolvedAtUtc,
            closedAtUtc = detail.ClosedAtUtc,
            canCustomerReply = detail.CanCustomerReply,
        });
    }

    /// <summary>TKT-02, and TKT-03's reopen path.</summary>
    [HttpPost("{id:guid}/messages")]
    [Authorize(Roles = RoleNames.Customer)]
    public async Task<IActionResult> AddCustomerMessage(Guid id, [FromBody] AddMessageRequest request, CancellationToken cancellationToken)
    {
        var validation = await addMessageValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await ticketService.AddCustomerMessageAsync(CurrentUserId, id, request.Body, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>TKT-02/TKT-07.</summary>
    [HttpPost("{id:guid}/agent-messages")]
    [Authorize(Roles = TicketStaffRoles)]
    public async Task<IActionResult> AddAgentMessage(Guid id, [FromBody] AddMessageRequest request, CancellationToken cancellationToken)
    {
        var validation = await addMessageValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var outcome = await ticketService.AddAgentMessageAsync(CurrentUserId, id, request.Body, request.IsInternalNote, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    [HttpPost("{id:guid}/pickup")]
    [Authorize(Roles = TicketStaffRoles)]
    public async Task<IActionResult> PickUp(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await ticketService.PickUpAsync(CurrentUserId, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    [HttpPost("{id:guid}/resolve")]
    [Authorize(Roles = TicketStaffRoles)]
    public async Task<IActionResult> Resolve(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await ticketService.ResolveAsync(CurrentUserId, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    [HttpPost("{id:guid}/close")]
    [Authorize(Roles = TicketStaffRoles)]
    public async Task<IActionResult> Close(Guid id, CancellationToken cancellationToken)
    {
        var outcome = await ticketService.CloseAsync(CurrentUserId, id, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    /// <summary>TKT-05.</summary>
    [HttpPut("{id:guid}/priority")]
    [Authorize(Roles = TicketStaffRoles)]
    public async Task<IActionResult> SetPriority(Guid id, [FromBody] SetPriorityRequest request, CancellationToken cancellationToken)
    {
        var validation = await setPriorityValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            foreach (var error in validation.Errors)
            {
                ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
            }

            return ValidationProblem(ModelState);
        }

        var priority = Enum.Parse<TicketPriority>(request.Priority, ignoreCase: true);
        var outcome = await ticketService.SetPriorityAsync(CurrentUserId, id, priority, cancellationToken);
        if (!outcome.Succeeded)
        {
            return Problem(statusCode: outcome.StatusCode, title: outcome.Error);
        }

        return NoContent();
    }

    private bool TryParseEnum<TEnum>(string? value, string paramName, out TEnum? parsed, out IActionResult? error)
        where TEnum : struct, Enum
    {
        parsed = null;
        error = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        if (!Enum.TryParse<TEnum>(value, ignoreCase: true, out var result))
        {
            ModelState.AddModelError(paramName, $"Unknown {paramName}.");
            error = ValidationProblem(ModelState);
            return false;
        }

        parsed = result;
        return true;
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub")!);
}
