namespace WealthBank.Domain.Entities;

/// <summary>
/// AI-04's fixed action catalog (docs/01-business-requirements.md §4.9's
/// "seed" table). The model picks from this enum, not free text, so every
/// suggestion is guaranteed executable - there is no action the AI can
/// suggest that doesn't map to a real, already-authorized endpoint.
/// </summary>
public enum NextBestActionType
{
    RequestDocument,
    EscalateToOfficer,
    EscalateToSupervisor,
    SendStatusUpdate,
    OfferCallback,
    ShareHelpArticle,
    ResolveTicket,
    ApologizeAndCompensate,
}
