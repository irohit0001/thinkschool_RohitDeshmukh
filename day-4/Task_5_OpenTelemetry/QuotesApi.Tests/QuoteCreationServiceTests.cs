using QuotesApi.Application;
using QuotesApi.Domain;
using QuotesApi.Tests.Fakes;

namespace QuotesApi.Tests;

public class QuoteCreationServiceTests
{
    private static readonly DateTimeOffset FixedTime =
        new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateAsync_StampsQuoteWithInjectedClockTime()
    {
        var clock = new FakeClock { UtcNow = FixedTime };
        var repository = new InMemoryQuoteRepository();
        var service = new QuoteCreationService(repository, clock);

        var quote = (await service.CreateAsync("Ada Lovelace", "That brain of mine is something more than merely mortal.", null, CancellationToken.None)).Value;

        Assert.Equal(FixedTime.UtcDateTime, quote.CreatedAt);
        Assert.Equal(DateTimeKind.Utc, quote.CreatedAt.Kind);
        Assert.Same(quote, Assert.Single(repository.Saved));
    }

    [Fact]
    public async Task CreateAsync_ReadsClockOnEveryCall_SoAdvancingTheClockChangesTheTimestamp()
    {
        var clock = new FakeClock { UtcNow = FixedTime };
        var service = new QuoteCreationService(new InMemoryQuoteRepository(), clock);

        var first = (await service.CreateAsync("Author", "First quote", null, CancellationToken.None)).Value;
        clock.UtcNow = FixedTime.AddMinutes(5);
        var second = (await service.CreateAsync("Author", "Second quote", null, CancellationToken.None)).Value;

        Assert.Equal(FixedTime.UtcDateTime, first.CreatedAt);
        Assert.Equal(FixedTime.AddMinutes(5).UtcDateTime, second.CreatedAt);
    }

    [Fact]
    public async Task CreateAsync_TrimsAuthorAndText()
    {
        var service = new QuoteCreationService(
            new InMemoryQuoteRepository(),
            new FakeClock { UtcNow = FixedTime });

        var quote = (await service.CreateAsync("  Ada  ", "  Some text  ", null, CancellationToken.None)).Value;

        Assert.Equal("Ada", quote.Author);
        Assert.Equal("Some text", quote.Text);
    }

    [Fact]
    public async Task CreateAsync_InvalidInput_ReturnsFailureAndSavesNothing()
    {
        var repository = new InMemoryQuoteRepository();
        var service = new QuoteCreationService(repository, new FakeClock { UtcNow = FixedTime });

        var result = await service.CreateAsync("  ", new string('x', 1001), null, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(
            [DomainErrorCode.InvalidAuthor, DomainErrorCode.InvalidText],
            result.Errors.Select(e => e.Code));
        Assert.Empty(repository.Saved);
    }
}
