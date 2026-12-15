namespace WealthBank.Application.Features.Applications;

public sealed record DecideApplicationAccessRequest(bool Approve, string? Note);
