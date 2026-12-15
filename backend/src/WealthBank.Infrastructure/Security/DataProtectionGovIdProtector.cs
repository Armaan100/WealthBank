using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.Security;

public sealed class DataProtectionGovIdProtector : IGovIdProtector
{
    // A "purpose" string scopes this protector to exactly this use - even
    // with the same master key, it can never decrypt (or be decrypted by)
    // ciphertext produced for an unrelated purpose elsewhere in the app.
    private const string Purpose = "WealthBank.CustomerProfile.GovId";

    private readonly IDataProtector protector;
    private readonly byte[] hashKey;

    public DataProtectionGovIdProtector(IDataProtectionProvider dataProtectionProvider, IOptions<SecurityOptions> options)
    {
        protector = dataProtectionProvider.CreateProtector(Purpose);
        hashKey = Encoding.UTF8.GetBytes(options.Value.GovIdHashKey);
    }

    public ProtectedGovId Protect(string rawGovId)
    {
        // Normalized first so "abcde1234f" and "ABCDE1234F" are recognized
        // as the same ID for both the uniqueness check and the mask.
        var normalized = Normalize(rawGovId);

        var ciphertext = protector.Protect(normalized);
        var hash = Convert.ToHexString(HMACSHA256.HashData(hashKey, Encoding.UTF8.GetBytes(normalized)));
        var masked = Mask(normalized);

        return new ProtectedGovId(ciphertext, hash, masked);
    }

    public string Unprotect(string ciphertext) => protector.Unprotect(ciphertext);

    private static string Normalize(string rawGovId) => rawGovId.Trim().ToUpperInvariant();

    private static string Mask(string normalized)
    {
        const int visibleChars = 4;
        if (normalized.Length <= visibleChars)
        {
            return normalized;
        }

        var hidden = new string('X', normalized.Length - visibleChars);
        return hidden + normalized[^visibleChars..];
    }
}
