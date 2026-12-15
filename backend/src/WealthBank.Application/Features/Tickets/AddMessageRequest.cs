namespace WealthBank.Application.Features.Tickets;

/// <summary>TKT-02. IsInternalNote is read by the agent endpoint only (TKT-07) - a customer's own message is never an internal note.</summary>
public sealed record AddMessageRequest(string Body, bool IsInternalNote = false);
