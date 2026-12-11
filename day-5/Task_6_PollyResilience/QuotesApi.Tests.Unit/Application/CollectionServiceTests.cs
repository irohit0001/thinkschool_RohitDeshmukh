using Microsoft.Extensions.Logging.Abstractions;
using QuotesApi.Application;
using QuotesApi.Domain;
using QuotesApi.Domain.Collections;
using QuotesApi.Models;
using QuotesApi.Repositories;
using QuotesApi.Tests.Unit.Fakes;

namespace QuotesApi.Tests.Unit.Application;

public class CollectionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AddItemAsync_ExistingQuote_StampsTheItemWithTheClockTimeAndSaves()
    {
        // Arrange
        var collection = Collection.Create("Favourites", "local|1");
        var collections = Substitute.For<ICollectionRepository>();
        collections.GetByIdAsync(collection.Id, Arg.Any<CancellationToken>()).Returns(collection);
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("Ada", "Text", Now).Value);
        var service = new CollectionService(collections, quotes, new FakeClock(Now), NullLogger<CollectionService>.Instance);

        // Act
        var updated = await service.AddItemAsync(collection.Id, 5, CancellationToken.None);

        // Assert
        updated.Items.Should().ContainSingle().Which.Should().Be(new CollectionItem(5, Now.UtcDateTime));
        await collections.Received(1).UpdateAsync(collection, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddItemAsync_UnknownQuote_ThrowsQuoteNotFoundAndSavesNothing()
    {
        // Arrange
        var collection = Collection.Create("Favourites", "local|1");
        var collections = Substitute.For<ICollectionRepository>();
        collections.GetByIdAsync(collection.Id, Arg.Any<CancellationToken>()).Returns(collection);
        var quotes = Substitute.For<IQuoteRepository>();
        var service = new CollectionService(collections, quotes, new FakeClock(Now), NullLogger<CollectionService>.Instance);

        // Act
        var act = () => service.AddItemAsync(collection.Id, 99, CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(DomainErrorCode.QuoteNotFound);
        collection.Items.Should().BeEmpty();
        await collections.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task AddItemAsync_UnknownCollection_ThrowsCollectionNotFound()
    {
        // Arrange
        var collections = Substitute.For<ICollectionRepository>();
        var quotes = Substitute.For<IQuoteRepository>();
        var service = new CollectionService(collections, quotes, new FakeClock(Now), NullLogger<CollectionService>.Instance);

        // Act
        var act = () => service.AddItemAsync(Guid.NewGuid(), 5, CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(DomainErrorCode.CollectionNotFound);
    }

    [Fact]
    public async Task AddItemAsync_QuoteAlreadyInTheCollection_ThrowsDuplicateQuote()
    {
        // Arrange
        var collection = Collection.Create("Favourites", "local|1");
        collection.AddItem(5, Now.UtcDateTime);
        var collections = Substitute.For<ICollectionRepository>();
        collections.GetByIdAsync(collection.Id, Arg.Any<CancellationToken>()).Returns(collection);
        var quotes = Substitute.For<IQuoteRepository>();
        quotes.GetByIdAsync(5, Arg.Any<CancellationToken>()).Returns(Quote.Create("Ada", "Text", Now).Value);
        var service = new CollectionService(collections, quotes, new FakeClock(Now), NullLogger<CollectionService>.Instance);

        // Act
        var act = () => service.AddItemAsync(collection.Id, 5, CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(DomainErrorCode.DuplicateQuote);
        await collections.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task RemoveItemAsync_ItemPresent_RemovesItAndSaves()
    {
        // Arrange
        var collection = Collection.Create("Favourites", "local|1");
        collection.AddItem(5, Now.UtcDateTime);
        var collections = Substitute.For<ICollectionRepository>();
        collections.GetByIdAsync(collection.Id, Arg.Any<CancellationToken>()).Returns(collection);
        var service = new CollectionService(collections, Substitute.For<IQuoteRepository>(), new FakeClock(Now), NullLogger<CollectionService>.Instance);

        // Act
        await service.RemoveItemAsync(collection.Id, 5, CancellationToken.None);

        // Assert
        collection.Items.Should().BeEmpty();
        await collections.Received(1).UpdateAsync(collection, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveItemAsync_ItemMissing_ThrowsItemNotFound()
    {
        // Arrange
        var collection = Collection.Create("Favourites", "local|1");
        var collections = Substitute.For<ICollectionRepository>();
        collections.GetByIdAsync(collection.Id, Arg.Any<CancellationToken>()).Returns(collection);
        var service = new CollectionService(collections, Substitute.For<IQuoteRepository>(), new FakeClock(Now), NullLogger<CollectionService>.Instance);

        // Act
        var act = () => service.RemoveItemAsync(collection.Id, 5, CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(DomainErrorCode.ItemNotFound);
    }

    [Fact]
    public async Task CreateAsync_ValidInput_SavesTheNewCollection()
    {
        // Arrange
        var collections = Substitute.For<ICollectionRepository>();
        var service = new CollectionService(collections, Substitute.For<IQuoteRepository>(), new FakeClock(Now), NullLogger<CollectionService>.Instance);

        // Act
        var created = await service.CreateAsync("  Favourites  ", "local|1", CancellationToken.None);

        // Assert
        created.Name.Should().Be("Favourites");
        created.OwnerId.Should().Be("local|1");
        await collections.Received(1).AddAsync(created, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("  ")]
    public async Task CreateAsync_NameTooShort_ThrowsInvalidNameAndSavesNothing(string name)
    {
        // Arrange
        var collections = Substitute.For<ICollectionRepository>();
        var service = new CollectionService(collections, Substitute.For<IQuoteRepository>(), new FakeClock(Now), NullLogger<CollectionService>.Instance);

        // Act
        var act = () => service.CreateAsync(name, "local|1", CancellationToken.None);

        // Assert
        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be(DomainErrorCode.InvalidName);
        await collections.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
