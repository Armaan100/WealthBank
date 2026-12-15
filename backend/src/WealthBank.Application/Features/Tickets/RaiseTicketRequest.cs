namespace WealthBank.Application.Features.Tickets;

/// <summary>TKT-01.</summary>
public sealed record RaiseTicketRequest(string Category, string Subject, string Description, Guid? LinkedApplicationId);
