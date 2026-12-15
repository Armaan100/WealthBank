namespace WealthBank.Application.Features.Applications;

/// <summary>BO-06: a reason code from the fixed list, plus an optional internal note never shown to the customer (TRK-04).</summary>
public sealed record RejectApplicationRequest(string ReasonCode, string? InternalNote);
