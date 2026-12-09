using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using QuotesApi.Endpoints;

namespace QuotesApi.Tests;

/// <summary>
/// POST /api/quotes end to end: rules from Quote.Create that the blank-only validator doesn't
/// check (length) come back as a 400 ValidationProblem keyed by field, and nothing is saved.
/// </summary>
public sealed class QuoteCreationEndpointTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"quotes-create-{Guid.NewGuid():N}.db");
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}"));
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    [Fact]
    public async Task Post_WithTooLongAuthorAndText_Returns400WithBothFieldErrors_AndSavesNothing()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/quotes",
            new QuoteInputRequest(new string('a', 201), new string('x', 1001)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Author", out _));
        Assert.True(errors.TryGetProperty("Text", out _));

        var list = await _client.GetFromJsonAsync<JsonElement>("/api/quotes");
        Assert.Equal(0, list.GetArrayLength());
    }

    [Fact]
    public async Task Post_WithMaxLengthValues_Returns201_WithTrimmedContent()
    {
        var text = new string('x', 1000);
        var response = await _client.PostAsJsonAsync(
            "/api/quotes",
            new QuoteInputRequest("  " + new string('a', 200) + "  ", text));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(200, body.GetProperty("author").GetString()!.Length);
        Assert.Equal(text, body.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Post_WithBlankAuthorAndTooLongText_ReportsOnlyTheAuthorError()
    {
        // Documents current behavior: the validator returns early on a blank field,
        // so Quote.Create never runs and the text-length error is not reported.
        var response = await _client.PostAsJsonAsync(
            "/api/quotes",
            new QuoteInputRequest(" ", new string('x', 1001)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.True(errors.TryGetProperty("Author", out _));
        Assert.False(errors.TryGetProperty("Text", out _));
    }
}
