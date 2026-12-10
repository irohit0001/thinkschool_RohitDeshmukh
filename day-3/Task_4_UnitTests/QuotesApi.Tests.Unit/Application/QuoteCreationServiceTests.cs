using QuotesApi.Application;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Tests.Unit.Fakes;

namespace QuotesApi.Tests.Unit.Application;

public class QuoteCreationServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateAsync_ValidInput_StampsCreatedAtWithTheClockTime()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        repository.AddAsync(Arg.Any<Quote>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<Quote>());
        var service = new QuoteCreationService(repository, new FakeClock(Now));

        // Act
        var result = await service.CreateAsync("Ada", "Text", ownerId: null, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.CreatedAt.Should().Be(Now.UtcDateTime);
    }

    [Fact]
    public async Task CreateAsync_ClockMovesBetweenCalls_EachQuoteGetsItsOwnTime()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        repository.AddAsync(Arg.Any<Quote>(), Arg.Any<CancellationToken>()).Returns(call => call.Arg<Quote>());
        var clock = new FakeClock(Now);
        var service = new QuoteCreationService(repository, clock);
        var first = await service.CreateAsync("Ada", "One", null, CancellationToken.None);

        // Act
        clock.UtcNow = Now.AddHours(2);
        var second = await service.CreateAsync("Ada", "Two", null, CancellationToken.None);

        // Assert
        (second.Value.CreatedAt - first.Value.CreatedAt).Should().Be(TimeSpan.FromHours(2));
    }

    [Fact]
    public async Task CreateAsync_OwnerGiven_SavesTheQuoteWithThatOwner()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        Quote? savedQuote = null;
        repository.AddAsync(Arg.Do<Quote>(q => savedQuote = q), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Quote>());
        var service = new QuoteCreationService(repository, new FakeClock(Now));

        // Act
        await service.CreateAsync("Ada", "Text", "local|7", CancellationToken.None);

        // Assert
        await repository.Received(1).AddAsync(Arg.Any<Quote>(), Arg.Any<CancellationToken>());
        savedQuote.Should().NotBeNull();
        savedQuote!.OwnerId.Should().Be("local|7");
    }

    [Fact]
    public async Task CreateAsync_PassesTheCallersCancellationTokenToTheRepository()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        CancellationToken passedToken = default;
        repository.AddAsync(Arg.Any<Quote>(), Arg.Do<CancellationToken>(t => passedToken = t))
            .Returns(call => call.Arg<Quote>());
        var service = new QuoteCreationService(repository, new FakeClock(Now));
        using var source = new CancellationTokenSource();

        // Act
        await service.CreateAsync("Ada", "Text", null, source.Token);

        // Assert
        await repository.Received(1).AddAsync(Arg.Any<Quote>(), Arg.Any<CancellationToken>());
        passedToken.Should().Be(source.Token);
    }

    [Fact]
    public async Task CreateAsync_InvalidInput_ReturnsFailureAndNeverTouchesTheRepository()
    {
        // Arrange
        var repository = Substitute.For<IQuoteRepository>();
        var service = new QuoteCreationService(repository, new FakeClock(Now));

        // Act
        var result = await service.CreateAsync(" ", new string('t', 1001), null, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().HaveCount(2);
        await repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
