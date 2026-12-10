using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Endpoints;
using QuotesApi.Extensions;

namespace QuotesApi.Tests.Auth;

/// <summary>
/// No real tenant is contacted: the Entra scheme gets a test RSA key in place of Microsoft's
/// published keys. Everything else (routing, issuer, audience, lifetime) is the real setup.
/// </summary>
public sealed class EntraAuthTests : IAsyncLifetime
{
    private const string TenantId = "11111111-1111-1111-1111-111111111111";
    private const string Audience = "22222222-2222-2222-2222-222222222222";
    private const string Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"quotes-entra-{Guid.NewGuid():N}.db");
    private readonly RsaSecurityKey _entraKey = new(RSA.Create(2048)) { KeyId = "test-key" };
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseTestJwt()
                .UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}")
                .UseSetting("Entra:TenantId", TenantId)
                .UseSetting("Entra:Audience", Audience);

            builder.ConfigureTestServices(services => services.PostConfigure<JwtBearerOptions>(AuthSchemes.Entra, options =>
            {
                var metadata = new OpenIdConnectConfiguration { Issuer = Issuer };
                metadata.SigningKeys.Add(_entraKey);
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(metadata);
            }));
        });
        _client = _factory.CreateClient();
        await _factory.SeedUserAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    [Fact]
    public async Task EntraAccessToken_CanCreateAQuote() =>
        Assert.Equal(HttpStatusCode.Created, await PostQuoteAsync(EntraToken()));

    [Fact]
    public async Task AppOnlyEntraToken_WithRoles_IsAccepted() =>
        Assert.Equal(HttpStatusCode.Created, await PostQuoteAsync(EntraToken(claim: new Claim("roles", "quotes.write"))));

    [Fact]
    public async Task LocalToken_StillWorks_WhenEntraIsConfigured() =>
        Assert.Equal(HttpStatusCode.Created, await PostQuoteAsync(await _client.LoginAsync()));

    [Fact]
    public async Task EntraToken_ForAnotherAudience_IsRejected() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync(EntraToken(audience: "someone-else")));

    [Fact]
    public async Task EntraToken_FromAnotherTenant_IsRejected() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync(
            EntraToken(issuer: "https://login.microsoftonline.com/33333333-3333-3333-3333-333333333333/v2.0")));

    [Fact]
    public async Task EntraV1Token_IsRejected() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync(EntraToken(issuer: $"https://sts.windows.net/{TenantId}/")));

    [Fact]
    public async Task ExpiredEntraToken_IsRejected() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync(EntraToken(expires: DateTime.UtcNow.AddMinutes(-5))));

    [Fact]
    public async Task EntraToken_SignedWithAnotherKey_IsRejected() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync(
            EntraToken(key: new RsaSecurityKey(RSA.Create(2048)) { KeyId = "test-key" })));

    [Fact]
    public async Task EntraToken_WithoutScopeOrRole_IsRejected() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync(EntraToken(claim: new Claim("name", "id token"))));

    [Fact]
    public async Task LocalKey_CannotForgeAnEntraToken()
    {
        var localKey = new SymmetricSecurityKey(Convert.FromBase64String(AuthTestSupport.SigningKey));
        var forged = EntraToken(key: localKey, algorithm: SecurityAlgorithms.HmacSha256);

        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync(forged));
    }

    [Fact]
    public async Task MalformedToken_Returns401_NotAServerError() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync("not.a.token"));

    // An opaque token (no dots, not JWT-shaped) cannot be routed by issuer. It must fall to the
    // local scheme and end in 401, not reach the Entra scheme or throw.
    [Fact]
    public async Task OpaqueNonJwtToken_Returns401() =>
        Assert.Equal(HttpStatusCode.Unauthorized, await PostQuoteAsync("opaque-token-without-dots"));

    [Fact]
    public async Task EntraToken_WithoutTheWriteScope_Gets403() =>
        Assert.Equal(HttpStatusCode.Forbidden, await PostQuoteAsync(EntraToken(claim: new Claim("scp", "access_as_user"))));

    [Fact]
    public async Task EntraUser_CanDeleteOwnQuote_ButAnotherEntraUserGets403()
    {
        var id = await CreateQuoteAsync(EntraToken(oid: "alice"));

        Assert.Equal(HttpStatusCode.Forbidden, await DeleteQuoteAsync(id, EntraToken(oid: "bob")));
        Assert.Equal(HttpStatusCode.NoContent, await DeleteQuoteAsync(id, EntraToken(oid: "alice")));
    }

    [Fact]
    public async Task SameSubjectFromTheOtherIssuer_IsNotTheOwner()
    {
        var local = await _client.LoginAsync();
        var localSubject = new JsonWebTokenHandler().ReadJsonWebToken(local).Subject;
        var id = await CreateQuoteAsync(local);

        Assert.Equal(HttpStatusCode.Forbidden, await DeleteQuoteAsync(id, EntraToken(oid: localSubject)));
    }

    private async Task<int> CreateQuoteAsync(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/quotes")
        {
            Content = JsonContent.Create(new QuoteInputRequest("Ada", "Text")),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private async Task<HttpStatusCode> DeleteQuoteAsync(int id, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/quotes/{id}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);
        return response.StatusCode;
    }

    private async Task<HttpStatusCode> PostQuoteAsync(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/quotes")
        {
            Content = JsonContent.Create(new QuoteInputRequest("Ada", "Text")),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);
        return response.StatusCode;
    }

    private string EntraToken(
        string issuer = Issuer,
        string audience = Audience,
        DateTime? expires = null,
        Claim? claim = null,
        SecurityKey? key = null,
        string oid = "entra-user-1",
        string algorithm = SecurityAlgorithms.RsaSha256)
    {
        var end = expires ?? DateTime.UtcNow.AddMinutes(10);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = end.AddMinutes(-15),
            NotBefore = end.AddMinutes(-15),
            Expires = end,
            Subject = new ClaimsIdentity([claim ?? new Claim("scp", "access_as_user quotes.write"), new Claim("oid", oid)]),
            SigningCredentials = new SigningCredentials(key ?? _entraKey, algorithm),
        });
    }
}
