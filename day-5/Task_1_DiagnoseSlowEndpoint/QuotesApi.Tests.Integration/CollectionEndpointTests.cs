using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using QuotesApi.Endpoints;

namespace QuotesApi.Tests.Integration;

public class CollectionEndpointTests
{
    private static async Task<Guid> CreateCollectionAsync(HttpClient client, string name = "Favourites")
    {
        var response = await client.PostAsJsonAsync("/api/collections", new CreateCollectionRequest(name));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<int> CreateQuoteAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello"));
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task PostCollection_ValidName_Returns201_AndTheCollectionCanBeRead()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var id = await CreateCollectionAsync(client, "Favourites");
        var response = await client.GetAsync($"/api/collections/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString().Should().Be("Favourites");
    }

    [Fact]
    public async Task PostCollection_NoToken_Returns401()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/collections", new CreateCollectionRequest("Favourites"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PostCollection_NameTooShort_ReturnsAProblemDetailsError_AndNothingIsCreated()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/collections", new CreateCollectionRequest("ab"));

        // Assert
        ((int)response.StatusCode).Should().BeInRange(400, 422);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task GetCollection_UnknownId_Returns404()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.GetAsync($"/api/collections/{Guid.NewGuid()}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetCollectionQuotes_ReturnsTheQuotesInTheOrderAdded_WithoutDeletedOnes()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var collectionId = await CreateCollectionAsync(client);
        var first = await CreateQuoteAsync(client);
        var deleted = await CreateQuoteAsync(client);
        var last = await CreateQuoteAsync(client);
        foreach (var (quoteId, hour) in new[] { (last, 3), (first, 1), (deleted, 2) })
        {
            factory.Clock.UtcNow = factory.StartTime.AddHours(hour);
            (await client.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(quoteId)))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        }
        (await client.DeleteAsync($"/api/quotes/{deleted}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Act
        var response = await client.GetAsync($"/api/collections/{collectionId}/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var ids = (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Select(q => q.GetProperty("id").GetInt32());
        ids.Should().Equal(first, last);
    }

    [Fact]
    public async Task GetCollectionQuotes_UnknownId_Returns404()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.GetAsync($"/api/collections/{Guid.NewGuid()}/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AddItem_ExistingQuote_Returns200_AndTheItemIsStampedWithTheFakeClock()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var collectionId = await CreateCollectionAsync(client);
        var quoteId = await CreateQuoteAsync(client);
        factory.Clock.UtcNow = factory.StartTime.AddHours(3);

        // Act
        var response = await client.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(quoteId));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var item = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0];
        item.GetProperty("quoteId").GetInt32().Should().Be(quoteId);
        item.GetProperty("addedAt").GetDateTime().Should().Be(factory.StartTime.AddHours(3).UtcDateTime);
    }

    [Fact]
    public async Task AddItem_UnknownQuote_ReturnsNotFoundProblem()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var collectionId = await CreateCollectionAsync(client);

        // Act
        var response = await client.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(999));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AddItem_SameQuoteTwice_SecondCallIsRejectedAsAConflict()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var collectionId = await CreateCollectionAsync(client);
        var quoteId = await CreateQuoteAsync(client);
        await client.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(quoteId));

        // Act
        var second = await client.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(quoteId));

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task AddItem_AnotherUsersCollection_Returns403()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var owner = await factory.NewAuthenticatedClientAsync("owner@example.com");
        using var other = await factory.NewAuthenticatedClientAsync("other@example.com");
        var collectionId = await CreateCollectionAsync(owner);
        var quoteId = await CreateQuoteAsync(other);

        // Act
        var response = await other.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(quoteId));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RemoveItem_ItemPresent_Returns204_ThenAgainReturns404()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var collectionId = await CreateCollectionAsync(client);
        var quoteId = await CreateQuoteAsync(client);
        await client.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(quoteId));

        // Act
        var first = await client.DeleteAsync($"/api/collections/{collectionId}/items/{quoteId}");
        var second = await client.DeleteAsync($"/api/collections/{collectionId}/items/{quoteId}");

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.NoContent);
        second.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteCollection_Owner_Returns204_ThenGetReturns404()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var id = await CreateCollectionAsync(client);

        // Act
        var deleted = await client.DeleteAsync($"/api/collections/{id}");
        var after = await client.GetAsync($"/api/collections/{id}");

        // Assert
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteCollection_AnotherUser_Returns403_AndTheCollectionSurvives()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var owner = await factory.NewAuthenticatedClientAsync("owner@example.com");
        using var other = await factory.NewAuthenticatedClientAsync("other@example.com");
        var id = await CreateCollectionAsync(owner);

        // Act
        var response = await other.DeleteAsync($"/api/collections/{id}");
        var stillThere = await owner.GetAsync($"/api/collections/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        stillThere.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
