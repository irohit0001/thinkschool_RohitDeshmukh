using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using QuotesApi.Endpoints;

namespace QuotesApi.Tests.Integration;

/// <summary>Quotes endpoints through the real pipeline. Each test gets its own factory, database and client.</summary>
public class QuoteEndpointTests
{
    [Fact]
    public async Task GetQuotes_FreshDatabase_ReturnsEmptyList()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.GetAsync("/api/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task PostQuote_ValidTokenAndBody_Returns201WithLocation_AndTheFakeClockTime()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        response.Headers.Location!.ToString().Should().Be($"/api/quotes/{body.GetProperty("id").GetInt32()}");
        body.GetProperty("createdAt").GetDateTime().Should().Be(factory.StartTime.UtcDateTime);
    }

    [Fact]
    public async Task PostQuote_NoToken_Returns401()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PostQuote_TokenWithoutWriteScope_Returns403()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync(scopes: "");

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello"));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task PostQuote_BlankAuthorAndText_Returns400ValidationProblemKeyedByField()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest(" ", ""));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("status").GetInt32().Should().Be(400);
        problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("Author", "Text");
    }

    [Fact]
    public async Task PostQuote_TextOver1000Characters_Returns400AndSavesNothing()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", new string('x', 1001)));
        var list = await client.GetFromJsonAsync<JsonElement>("/api/quotes");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        list.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task GetQuoteById_AfterCreate_ReturnsThatQuote()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var created = await (await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello")))
            .Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();

        // Act
        var response = await client.GetAsync($"/api/quotes/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("text").GetString().Should().Be("Hello");
    }

    [Fact]
    public async Task GetQuoteById_UnknownId_Returns404()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.GetAsync("/api/quotes/999");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetQuotes_ThreeQuotesPageSizeTwo_ReturnsTwoThenOne()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        foreach (var text in new[] { "one", "two", "three" })
            await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", text));

        // Act
        var first = await client.GetFromJsonAsync<JsonElement>("/api/quotes?page=1&size=2");
        var second = await client.GetFromJsonAsync<JsonElement>("/api/quotes?page=2&size=2");

        // Assert
        first.GetArrayLength().Should().Be(2);
        second.GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task DeleteQuote_OwnerDeletesIt_Returns204_ThenGetReturns404()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();
        var created = await (await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello")))
            .Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();

        // Act
        var deleted = await client.DeleteAsync($"/api/quotes/{id}");
        var after = await client.GetAsync($"/api/quotes/{id}");

        // Assert
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteQuote_AnotherUsersQuote_Returns403_AndTheQuoteSurvives()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var owner = await factory.NewAuthenticatedClientAsync("owner@example.com");
        using var other = await factory.NewAuthenticatedClientAsync("other@example.com");
        var created = await (await owner.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Mine")))
            .Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();

        // Act
        var response = await other.DeleteAsync($"/api/quotes/{id}");
        var stillThere = await owner.GetAsync($"/api/quotes/{id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        stillThere.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteQuote_NoToken_Returns401()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.DeleteAsync("/api/quotes/1");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
