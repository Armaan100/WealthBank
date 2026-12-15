namespace WealthBank.Application.Features.Auth;

/// <summary>The body the frontend's verify-email page sends, read from the link's query string.</summary>
public sealed record ConfirmEmailRequest(Guid UserId, string Token);
