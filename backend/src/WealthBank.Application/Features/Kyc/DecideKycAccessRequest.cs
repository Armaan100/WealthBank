namespace WealthBank.Application.Features.Kyc;

public sealed record DecideKycAccessRequest(bool Approve, string? Note);
