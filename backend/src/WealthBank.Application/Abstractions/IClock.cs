namespace WealthBank.Application.Abstractions;

/// <summary>
/// Wraps "what time is it right now" behind an interface instead of calling
/// DateTime.UtcNow directly everywhere. Why this matters: a unit test that
/// asserts "ConsentAcceptedAtUtc was set correctly" can inject a fixed,
/// known time instead of racing against the real clock - the same reason
/// you'd mock Date.now() in a Jest test rather than asserting against
/// whatever the real timestamp happens to be at test-run time.
/// </summary>
public interface IClock
{
    DateTime UtcNow { get; }
}
