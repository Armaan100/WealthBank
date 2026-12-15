namespace WealthBank.Application.Features.Kyc;

/// <summary>FILE-05: a reason code from the fixed list, plus an optional free-text comment.</summary>
public sealed record RejectDocumentRequest(string ReasonCode, string? Comment);
