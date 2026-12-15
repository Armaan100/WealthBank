namespace WealthBank.Application.Features.AiAssistant;

/// <summary>AI-08.</summary>
public sealed record SubmitFeedbackRequest(bool IsHelpful, string? Comment);
