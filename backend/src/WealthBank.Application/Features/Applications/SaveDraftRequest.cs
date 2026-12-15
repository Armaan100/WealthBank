namespace WealthBank.Application.Features.Applications;

/// <summary>APP-04: the wizard's product-specific fields (amount, tenure, purpose, ...), autosaved as plain string values - validated against each product's own field list in ApplicationService, not here (the set of valid keys depends on which product this application is for).</summary>
public sealed record SaveDraftRequest(IReadOnlyDictionary<string, string> Fields);
