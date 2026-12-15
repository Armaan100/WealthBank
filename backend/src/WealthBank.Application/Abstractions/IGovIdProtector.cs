namespace WealthBank.Application.Abstractions;

/// <summary>
/// PROF-04/PROF-08. Turns a raw government ID into the three forms
/// CustomerProfile actually stores: an encrypted value (decryptable, for the
/// owner's own edit screen), a deterministic keyed hash (for the
/// cross-customer uniqueness check - Protect() alone can't be used for that,
/// since it's deliberately non-deterministic), and a masked display form.
/// A thin seam over ASP.NET Core Data Protection, kept out of Infrastructure
/// callers' hands directly so ProfileService never touches crypto details.
/// </summary>
public interface IGovIdProtector
{
    ProtectedGovId Protect(string rawGovId);

    string Unprotect(string ciphertext);
}

public sealed record ProtectedGovId(string Ciphertext, string Hash, string Masked);
