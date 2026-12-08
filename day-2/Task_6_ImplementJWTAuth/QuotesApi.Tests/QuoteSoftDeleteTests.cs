using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using QuotesApi.Endpoints;
using QuotesApi.Tests.Auth;

namespace QuotesApi.Tests;

/// <summary>
/// Soft delete is enforced in the backend (EF query filter): once the flag is set,
/// no endpoint returns the quote.
/// </summary>
public sealed class QuoteSoftDeleteTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"quotes-softdelete-{Guid.NewGuid():N}.db");
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseTestJwt().UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}"));
        _client = _factory.CreateClient();
        await _client.AuthenticateAsync(_factory);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    [Fact]
    public async Task DeletedQuote_IsNotReturned()
    {
        var created = await _client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Some text"));
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/quotes/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/quotes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/quotes/{id}")).StatusCode);
        var list = await _client.GetFromJsonAsync<JsonElement>("/api/quotes");
        Assert.Equal(0, list.GetArrayLength());
    }
}
