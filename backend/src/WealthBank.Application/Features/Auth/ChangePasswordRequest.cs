namespace WealthBank.Application.Features.Auth;

/// <summary>AUTH-09, and general self-service password changes.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
