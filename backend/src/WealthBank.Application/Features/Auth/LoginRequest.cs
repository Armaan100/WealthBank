namespace WealthBank.Application.Features.Auth;

/// <summary>The shape of a POST /api/auth/login request body (AUTH-04).</summary>
public sealed record LoginRequest(string Email, string Password);
