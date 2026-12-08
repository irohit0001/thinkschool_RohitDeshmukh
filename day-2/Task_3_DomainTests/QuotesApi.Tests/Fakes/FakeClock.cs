using QuotesApi.Application;

namespace QuotesApi.Tests.Fakes;

/// <summary>
/// Test clock: returns exactly the time the test sets, so assertions can use equality
/// instead of "close enough" checks, and no test ever has to sleep.
/// </summary>
public sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; }
}
