namespace WealthBank.Application.Features.Applications;

/// <summary>APP-03 step 1: which product the wizard is for.</summary>
public sealed record StartApplicationRequest(string ProductCode);
