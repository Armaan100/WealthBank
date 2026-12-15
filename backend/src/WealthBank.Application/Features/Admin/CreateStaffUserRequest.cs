namespace WealthBank.Application.Features.Admin;

/// <summary>ADM-01.</summary>
public sealed record CreateStaffUserRequest(string FullName, string Email, string Role);
