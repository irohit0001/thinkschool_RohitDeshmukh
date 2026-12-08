using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Endpoints;
using QuotesApi.Tests.Auth;
using QuotesApi.Models;

namespace QuotesApi.Tests.Cancellation;

/// <summary>
/// Hosts the real app (real endpoints, services, repositories, EF Core, SQLite file) in memory
/// and checks that a client disconnect cancels the request all the way down to the SQL command.
/// </summary>
public sealed class CollectionCancellationTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"quotes-cancel-{Guid.NewGuid():N}.db");
    private readonly BlockingCommandInterceptor _interceptor = new();
    private readonly ResponseStatusRecorder _recorder = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseTestJwt().UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}");
            builder.ConfigureServices(services =>
            {
                services.ConfigureDbContext<QuotesDbContext>(options => options.AddInterceptors(_interceptor));
                services.AddSingleton(_recorder);
                services.AddSingleton<IStartupFilter, ResponseStatusRecorder.StartupFilter>();
            });
        });
        _client = _factory.CreateClient();
        await _client.AuthenticateAsync(_factory);
    }

    public async Task DisposeAsync()
    {
        _interceptor.Dispose();
        _client.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    [Fact]
    public async Task AddItem_ClientCancelsWhileDatabaseIsWriting_Returns499AndSavesNothing()
    {
        var (collectionId, quoteId) = await SeedCollectionAndQuoteAsync();

        // Hold the request at the point where EF writes the new item to the database.
        _interceptor.BlockWhenSqlContains = "INSERT INTO \"CollectionItems\"";
        _recorder.Matches = ctx =>
            ctx.Request.Method == HttpMethods.Post && ctx.Request.Path.Value!.EndsWith("/items");

        using var cts = new CancellationTokenSource();
        var request = _client.PostAsJsonAsync(
            $"/api/collections/{collectionId}/items",
            new AddCollectionItemRequest(quoteId),
            cts.Token);

        await _interceptor.Reached.WaitAsync(Timeout);   // the request is now mid-write
        cts.Cancel();                                     // the client gives up

        // EF Core received a cancelled token. This only happens if every layer passed it on;
        // otherwise the command keeps waiting and WaitAsync times out.
        await _interceptor.ObservedCancellation.WaitAsync(Timeout);

        // Client side: the call is cancelled, no response arrives.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.WaitAsync(Timeout));

        // Server side: the request ended with 499 Client Closed Request.
        Assert.Equal(StatusCodes.Status499ClientClosedRequest, await _recorder.Status.WaitAsync(Timeout));

        // The operation did not complete: the item was never saved.
        _interceptor.BlockWhenSqlContains = null;
        var collection = await _client.GetFromJsonAsync<CollectionResponse>($"/api/collections/{collectionId}");
        Assert.NotNull(collection);
        Assert.Empty(collection.Items);
    }

    [Fact]
    public async Task AddItem_NotCancelled_SavesItem()
    {
        // Control case: same request with no block and no cancel succeeds.
        var (collectionId, quoteId) = await SeedCollectionAndQuoteAsync();

        var response = await _client.PostAsJsonAsync(
            $"/api/collections/{collectionId}/items",
            new AddCollectionItemRequest(quoteId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var collection = await _client.GetFromJsonAsync<CollectionResponse>($"/api/collections/{collectionId}");
        Assert.Equal(quoteId, Assert.Single(collection!.Items).QuoteId);
    }

    private async Task<(Guid CollectionId, int QuoteId)> SeedCollectionAndQuoteAsync()
    {
        var quoteResponse = await _client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Some text"));
        quoteResponse.EnsureSuccessStatusCode();
        var quote = await quoteResponse.Content.ReadFromJsonAsync<CreatedQuote>();

        var collectionResponse = await _client.PostAsJsonAsync(
            "/api/collections",
            new CreateCollectionRequest("Favourites", "owner-1"));
        collectionResponse.EnsureSuccessStatusCode();
        var collection = await collectionResponse.Content.ReadFromJsonAsync<CollectionResponse>();

        return (collection!.Id, quote!.Id);
    }

    // Quote has private setters, so read only the id from the POST response.
    private sealed record CreatedQuote(int Id);
}
