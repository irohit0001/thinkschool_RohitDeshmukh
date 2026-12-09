using QuotesApi.Application;

namespace QuotesApi.Infrastructure;

/// <summary>
/// Production clock. Stateless, so it is safe to share as a singleton: every read of
/// UtcNow asks the OS for the current time; nothing is captured at construction.
/// </summary>
public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
