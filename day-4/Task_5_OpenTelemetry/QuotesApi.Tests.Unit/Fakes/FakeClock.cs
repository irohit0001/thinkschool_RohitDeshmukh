using QuotesApi.Application;

namespace QuotesApi.Tests.Unit.Fakes;

/// <summary>Returns exactly the time a test sets, so assertions use equality and no test sleeps.</summary>
public sealed class FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}
