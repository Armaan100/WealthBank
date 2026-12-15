namespace WealthBank.Application.Abstractions;

/// <summary>
/// Staff-facing customer search. "Access" here means the same thing it
/// means everywhere else in this app: a live assignment link, not just
/// being able to see an open pool. Main Admin searches every customer;
/// everyone else only finds customers connected to them (or, for a
/// SubAdmin, to the Officers/Agents they created) through a currently
/// assigned KYC case, application, or ticket.
/// </summary>
public interface ICustomerDirectoryService
{
    Task<IReadOnlyList<CustomerSearchResult>> SearchAsync(
        Guid callerUserId, string callerRole, string? query, CancellationToken cancellationToken);
}

public sealed record CustomerSearchResult(
    Guid CustomerUserId, string FullName, string Email, string KycOverallStatus);
