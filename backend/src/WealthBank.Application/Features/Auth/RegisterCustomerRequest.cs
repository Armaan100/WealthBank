namespace WealthBank.Application.Features.Auth;

/// <summary>The shape of a POST /api/auth/register request body (AUTH-01).</summary>
public sealed record RegisterCustomerRequest(
    string FullName,
    string Email,
    string MobileNumber,
    string Password,
    bool AcceptedTerms);
