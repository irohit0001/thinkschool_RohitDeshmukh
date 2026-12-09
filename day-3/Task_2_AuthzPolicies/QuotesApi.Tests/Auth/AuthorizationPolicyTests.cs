using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Endpoints;
using QuotesApi.Models;

namespace QuotesApi.Tests.Auth;

/// <summary>Both policies through the real pipeline, with tokens from the real login endpoint.</summary>
public sealed class AuthorizationPolicyTests : IAsyncLifetime
{
    private const string Alice = "alice@example.com";
    private const string Bob = "bob@example.com";
    private const string Reader = "reader@example.com";

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"quotes-authz-{Guid.NewGuid():N}.db");
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseTestJwt().UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}"));
        _client = _factory.CreateClient();
        await _factory.SeedUserAsync(Alice);
        await _factory.SeedUserAsync(Bob);
        await _factory.SeedUserAsync(Reader, scopes: "");
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    // Claim-based policy: can-edit-quotes

    [Fact]
    public async Task CanEditQuotes_UserWithoutTheScope_Gets403_AndNothingIsSaved()
    {
        await SignInAsync(Reader);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync()).StatusCode);
        Assert.Equal("[]", await _client.GetStringAsync("/api/quotes"));
    }

    [Fact]
    public async Task CanEditQuotes_UserWithoutTheScope_CannotDeleteEither()
    {
        await SignInAsync(Alice);
        var id = await CreateAsync();

        await SignInAsync(Reader);

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.DeleteAsync($"/api/quotes/{id}")).StatusCode);
    }

    [Theory]
    [InlineData("quotes.read")]
    [InlineData("quotes.write.extra")]
    [InlineData("QUOTES.WRITE")]
    public async Task CanEditQuotes_OtherScopeValues_Get403(string scope)
    {
        await _factory.SeedUserAsync("other@example.com", scope);
        await SignInAsync("other@example.com");

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync()).StatusCode);
    }

    [Fact]
    public async Task CanEditQuotes_ScopeAmongOthers_IsEnough()
    {
        await _factory.SeedUserAsync("many@example.com", "quotes.read quotes.write");
        await SignInAsync("many@example.com");

        Assert.Equal(HttpStatusCode.Created, (await PostAsync()).StatusCode);
    }

    // Custom requirement: can-delete-own-quote

    [Fact]
    public async Task CanDeleteOwnQuote_AnotherWriter_Gets403_AndTheQuoteSurvives()
    {
        await SignInAsync(Alice);
        var id = await CreateAsync();

        await SignInAsync(Bob);

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.DeleteAsync($"/api/quotes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/quotes/{id}")).StatusCode);
    }

    [Fact]
    public async Task CanDeleteOwnQuote_TheOwner_Gets204()
    {
        await SignInAsync(Alice);
        var id = await CreateAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/quotes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/quotes/{id}")).StatusCode);
    }

    [Fact]
    public async Task CanDeleteOwnQuote_QuoteWithoutAnOwner_Gets403()
    {
        int id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
            var quote = Quote.Create("Ada", "Created before ownership", DateTimeOffset.UtcNow).Value;
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            id = quote.Id;
        }

        await SignInAsync(Alice);

        Assert.Equal(HttpStatusCode.Forbidden, (await _client.DeleteAsync($"/api/quotes/{id}")).StatusCode);
    }

    [Fact]
    public async Task MissingQuote_Returns404_NotForbidden()
    {
        await SignInAsync(Alice);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync("/api/quotes/999")).StatusCode);
    }

    [Fact]
    public async Task NoToken_Gets401_Not403() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync()).StatusCode);

    [Fact]
    public async Task OwnerId_IsNotExposedByTheApi()
    {
        await SignInAsync(Alice);
        var id = await CreateAsync();

        var body = await _client.GetStringAsync($"/api/quotes/{id}");

        Assert.DoesNotContain("owner", body, StringComparison.OrdinalIgnoreCase);
    }

    private async Task SignInAsync(string email) =>
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", await _client.LoginAsync(email));

    private Task<HttpResponseMessage> PostAsync() =>
        _client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Text"));

    private async Task<int> CreateAsync()
    {
        var response = await PostAsync();
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }
}
