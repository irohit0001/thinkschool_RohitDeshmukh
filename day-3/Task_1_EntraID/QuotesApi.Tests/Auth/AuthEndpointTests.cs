using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Endpoints;

namespace QuotesApi.Tests.Auth;

public sealed class AuthEndpointTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"quotes-auth-{Guid.NewGuid():N}.db");
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = Create();
        _client = _factory.CreateClient();
        await _factory.SeedUserAsync();
    }

    private WebApplicationFactory<Program> Create(string? key = null, int? minutes = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseTestJwt(key, minutes).UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}"));

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokenPair()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email = "  TESTER@example.com ", password = AuthTestSupport.Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, body.EnumerateObject().Count());
        Assert.Equal(2, body.GetProperty("access_token").GetString()!.Count(c => c == '.'));
        Assert.False(string.IsNullOrEmpty(body.GetProperty("refresh_token").GetString()));
        Assert.Equal(900, body.GetProperty("expires_in").GetInt32());
    }

    [Theory]
    [InlineData("tester@example.com", "wrong")]
    [InlineData("nobody@example.com", AuthTestSupport.Password)]
    public async Task Login_WithBadCredentials_Returns401(string email, string password)
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithBlankFields_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email = " ", password = "" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostAndDeleteQuotes_WithoutToken_Return401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Text"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.DeleteAsync("/api/quotes/1")).StatusCode);
    }

    [Fact]
    public async Task GetQuotes_WithoutToken_StaysOpen()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/quotes")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/quotes/999")).StatusCode);
    }

    [Fact]
    public async Task PostAndDeleteQuotes_WithToken_Succeed()
    {
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await _client.LoginAsync());

        var created = await _client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Text"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/quotes/{id}")).StatusCode);
    }

    [Fact]
    public async Task Token_SignedWithDifferentKey_Returns401()
    {
        using var other = Create(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
        using var otherClient = other.CreateClient();
        var foreignToken = await otherClient.LoginAsync();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Text"))).StatusCode);
    }

    [Fact]
    public async Task ExpiredToken_Returns401()
    {
        // Lifetime of 1 minute, so mint it with a clock far enough in the past to be expired beyond skew.
        using var expiring = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseTestJwt().UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}")
             .ConfigureServices(s => s.AddSingleton<QuotesApi.Application.IClock>(new Fakes.FakeClock { UtcNow = DateTimeOffset.UtcNow.AddHours(-1) })));
        using var c = expiring.CreateClient();
        var stale = await c.LoginAsync();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stale);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Text"))).StatusCode);
    }
}
