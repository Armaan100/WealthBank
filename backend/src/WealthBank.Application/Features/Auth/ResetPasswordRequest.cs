namespace WealthBank.Application.Features.Auth;

public sealed record ResetPasswordRequest(Guid UserId, string Token, string NewPassword);
