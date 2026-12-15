namespace WealthBank.Application.Abstractions;

/// <summary>
/// AI-06: masks gov ID numbers, account numbers, emails and phone numbers
/// in free text before it leaves our process for the LLM. Deterministic
/// regex, not a cloud PII-detection service - see explain/ for why that's
/// the right tradeoff at this scope (a fixed, known set of formats).
/// </summary>
public interface IPiiRedactor
{
    string Redact(string text);
}
