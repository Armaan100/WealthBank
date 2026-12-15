using System.Text.RegularExpressions;
using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.AiAssistant;

/// <summary>
/// AI-06. Deterministic and auditable on purpose - see explain/ for why a
/// cloud PII-detection service (e.g. AWS Comprehend) would be the wrong
/// tool here: our protected-data shapes (PAN, account number, email,
/// phone) are fixed and well-known, so a precise regex is both cheaper and
/// more predictable than a general-purpose NLP detector.
/// </summary>
public sealed partial class RegexPiiRedactor : IPiiRedactor
{
    public string Redact(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        // Order matters: email first (it contains digits/letters that the
        // later, broader patterns would otherwise also match), then phone,
        // then the PAN shape, then any other long digit run (account/card
        // numbers) that survived.
        var redacted = EmailPattern().Replace(text, "[EMAIL]");
        redacted = PhonePattern().Replace(redacted, "[PHONE]");
        redacted = PanPattern().Replace(redacted, "[GOV_ID]");
        redacted = AccountNumberPattern().Replace(redacted, "[ACCOUNT_NUMBER]");

        return redacted;
    }

    [GeneratedRegex(@"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}")]
    private static partial Regex EmailPattern();

    // Indian mobile numbers: optional +91/91 prefix, then a 10-digit number
    // starting 6-9. Matches with or without spaces/hyphens between groups.
    [GeneratedRegex(@"(?:\+?91[-\s]?)?[6-9]\d{9}\b")]
    private static partial Regex PhonePattern();

    // PAN shape: 5 letters, 4 digits, 1 letter - see UpdateProfileRequestValidator's own regex.
    [GeneratedRegex(@"\b[A-Za-z]{5}[0-9]{4}[A-Za-z]{1}\b")]
    private static partial Regex PanPattern();

    // Anything else that's a run of 9-18 digits (bank account / card
    // numbers): wide enough to catch real account numbers, narrow enough
    // not to eat ordinary small numbers (amounts, dates, ticket IDs).
    [GeneratedRegex(@"\b\d{9,18}\b")]
    private static partial Regex AccountNumberPattern();
}
