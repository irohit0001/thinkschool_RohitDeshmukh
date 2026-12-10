namespace QuotesApi.Application;

/// <summary>
/// The single source of "now" for application logic. Inject this instead of reading
/// DateTime.UtcNow directly, so tests can substitute a fixed clock.
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
