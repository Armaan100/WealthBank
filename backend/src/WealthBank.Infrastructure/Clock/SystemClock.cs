using WealthBank.Application.Abstractions;

namespace WealthBank.Infrastructure.Clock;

/// <summary>The real implementation: just reads the actual system clock.</summary>
public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
