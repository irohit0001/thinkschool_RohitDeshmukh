using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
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
/// The whole auth story in one place, through the real pipeline: every mutating endpoint answers
/// 401 to an anonymous caller, 403 to a caller who fails its policy and 2xx to one who passes;
/// expired tokens and revoked refresh chains are rejected.
/// </summary>
public sealed class EndToEndAuthTests : IAsyncLifetime
{
    private const string TenantId = "11111111-1111-1111-1111-111111111111";
    private const string Audience = "22222222-2222-2222-2222-222222222222";
    private const string Issuer = $"https://login.microsoftonline.com/{TenantId}/v2.0";
    private const string Owner = "owner@example.com";
    private const string OtherWriter = "other@example.com";
    private const string ReadOnly = "readonly@example.com";

    public enum Mutation
    {
        CreateQuote,
        DeleteQuote,
        CreateCollection,
        DeleteCollection,
        AddCollectionItem,
        RemoveCollectionItem,
    }

    public static TheoryData<Mutation> Mutations => new(Enum.GetValues<Mutation>());

    // Mutations whose policy includes "must own the target".
    public static TheoryData<Mutation> OwnerOnlyMutations => new(
        Mutation.DeleteQuote, Mutation.DeleteCollection, Mutation.AddCollectionItem, Mutation.RemoveCollectionItem);

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"quotes-e2e-{Guid.NewGuid():N}.db");
    private readonly RsaSecurityKey _entraKey = new(RSA.Create(2048)) { KeyId = "test-key" };
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;
    private int _quoteId;
    private int _spareQuoteId;
    private Guid _collectionId;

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
        await _factory.SeedUserAsync(Owner);
        await _factory.SeedUserAsync(OtherWriter);
        await _factory.SeedUserAsync(ReadOnly, scopes: "");

        // Owner's data: two quotes, and a collection that already holds the first one.
        var token = await _client.LoginAsync(Owner);
        _quoteId = await CreateQuoteAsync(token);
        _spareQuoteId = await CreateQuoteAsync(token);
        var created = await Send(HttpMethod.Post, "/api/collections", token, new CreateCollectionRequest("Favourites"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        _collectionId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var added = await Send(HttpMethod.Post, $"/api/collections/{_collectionId}/items", token, new AddCollectionItemRequest(_quoteId));
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    // 401: anonymous

    [Theory, MemberData(nameof(Mutations))]
    public async Task Anonymous_Gets401(Mutation mutation) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Run(mutation, token: null)).StatusCode);

    // 403: authenticated, wrong policy

    [Theory, MemberData(nameof(Mutations))]
    public async Task SignedInWithoutTheWriteScope_Gets403(Mutation mutation) =>
        Assert.Equal(HttpStatusCode.Forbidden, (await Run(mutation, await _client.LoginAsync(ReadOnly))).StatusCode);

    [Theory, MemberData(nameof(OwnerOnlyMutations))]
    public async Task WriterWhoDoesNotOwnTheTarget_Gets403(Mutation mutation) =>
        Assert.Equal(HttpStatusCode.Forbidden, (await Run(mutation, await _client.LoginAsync(OtherWriter))).StatusCode);

    [Fact]
    public async Task EntraTokenWithoutTheWriteScope_Gets403() =>
        Assert.Equal(HttpStatusCode.Forbidden, (await Run(Mutation.CreateQuote, EntraToken(scopes: "access_as_user"))).StatusCode);

    // 2xx: authenticated, right policy

    [Theory, MemberData(nameof(Mutations))]
    public async Task OwnerWithTheWriteScope_Succeeds(Mutation mutation)
    {
        var response = await Run(mutation, await _client.LoginAsync(Owner));

        Assert.Equal(ExpectedSuccess(mutation), response.StatusCode);
    }

    [Fact]
    public async Task EntraTokenWithTheWriteScope_Succeeds() =>
        Assert.Equal(HttpStatusCode.Created, (await Run(Mutation.CreateQuote, EntraToken(scopes: "access_as_user quotes.write"))).StatusCode);

    [Fact]
    public async Task CreatingACollection_IgnoresAnOwnerSentInTheBody()
    {
        var token = await _client.LoginAsync(OtherWriter);

        // "local|1" is the key of the first seeded user, Owner. If the body were honoured, Owner would own this.
        var created = await Send(HttpMethod.Post, "/api/collections", token, new { name = "Mine", ownerId = "local|1" });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Delete, $"/api/collections/{id}", await _client.LoginAsync(Owner))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, $"/api/collections/{id}", token)).StatusCode);
    }

    // 401: expired tokens

    [Theory, MemberData(nameof(Mutations))]
    public async Task ExpiredLocalToken_Gets401(Mutation mutation) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Run(mutation, ExpiredLocalToken())).StatusCode);

    [Fact]
    public async Task ExpiredEntraToken_Gets401() =>
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Run(Mutation.CreateQuote, EntraToken(scopes: "quotes.write", expires: DateTime.UtcNow.AddMinutes(-5)))).StatusCode);

    // 401: revoked refresh chain

    [Fact]
    public async Task ReusingARotatedRefreshToken_RevokesTheChain_SoRefreshGets401()
    {
        var first = await LoginForRefreshTokenAsync();
        var second = await RefreshAsync(first);
        Assert.Equal(HttpStatusCode.OK, second.Status);

        var reuse = await RefreshAsync(first);
        var newest = await RefreshAsync(second.RefreshToken!);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.Status);
        Assert.Equal(HttpStatusCode.Unauthorized, newest.Status);
    }

    [Fact]
    public async Task LoggedOutRefreshToken_Gets401()
    {
        var token = await LoginForRefreshTokenAsync();
        var logout = await _client.PostAsJsonAsync("/api/auth/logout", new { refresh_token = token });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(token)).Status);
    }

    // Safety net: a new mutating endpoint cannot ship without a policy.

    [Fact]
    public void EveryMutatingEndpoint_HasAPolicy_ExceptTheLoginFlow()
    {
        var anonymousByDesign = new[] { "/api/auth/login", "/api/auth/refresh", "/api/auth/logout" };
        var mutating = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<HttpMethodMetadata>() is { } m
                && m.HttpMethods.Any(h => h is "POST" or "PUT" or "PATCH" or "DELETE"))
            .ToList();

        Assert.NotEmpty(mutating);
        foreach (var endpoint in mutating)
        {
            var pattern = endpoint.RoutePattern.RawText!;
            if (anonymousByDesign.Contains(pattern))
            {
                Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
                continue;
            }

            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy);
            Assert.True(policies.Any(p => !string.IsNullOrEmpty(p)), $"{pattern} has no authorization policy");
        }
    }

    private static HttpStatusCode ExpectedSuccess(Mutation mutation) => mutation switch
    {
        Mutation.CreateQuote or Mutation.CreateCollection => HttpStatusCode.Created,
        Mutation.AddCollectionItem => HttpStatusCode.OK,
        _ => HttpStatusCode.NoContent,
    };

    private Task<HttpResponseMessage> Run(Mutation mutation, string? token) => mutation switch
    {
        Mutation.CreateQuote => Send(HttpMethod.Post, "/api/quotes", token, new QuoteInputRequest("Ada", "Text")),
        Mutation.DeleteQuote => Send(HttpMethod.Delete, $"/api/quotes/{_quoteId}", token),
        Mutation.CreateCollection => Send(HttpMethod.Post, "/api/collections", token, new CreateCollectionRequest("Reading list")),
        Mutation.DeleteCollection => Send(HttpMethod.Delete, $"/api/collections/{_collectionId}", token),
        Mutation.AddCollectionItem => Send(HttpMethod.Post, $"/api/collections/{_collectionId}/items", token, new AddCollectionItemRequest(_spareQuoteId)),
        Mutation.RemoveCollectionItem => Send(HttpMethod.Delete, $"/api/collections/{_collectionId}/items/{_quoteId}", token),
        _ => throw new ArgumentOutOfRangeException(nameof(mutation)),
    };

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    private async Task<int> CreateQuoteAsync(string token)
    {
        var response = await Send(HttpMethod.Post, "/api/quotes", token, new QuoteInputRequest("Ada", "Text"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private async Task<string> LoginForRefreshTokenAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email = Owner, password = AuthTestSupport.Password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString()!;
    }

    private async Task<(HttpStatusCode Status, string? RefreshToken)> RefreshAsync(string refreshToken)
    {
        var response = await _client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = refreshToken });
        if (!response.IsSuccessStatusCode) return (response.StatusCode, null);
        return (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refresh_token").GetString());
    }

    private static string ExpiredLocalToken()
    {
        var expires = DateTime.UtcNow.AddMinutes(-5);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "QuotesApi",
            Audience = "QuotesApi.Clients",
            IssuedAt = expires.AddMinutes(-15),
            NotBefore = expires.AddMinutes(-15),
            Expires = expires,
            Subject = new ClaimsIdentity([new Claim("sub", "1"), new Claim("scope", "quotes.write")]),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Convert.FromBase64String(AuthTestSupport.SigningKey)), SecurityAlgorithms.HmacSha256),
        });
    }

    private string EntraToken(string scopes, DateTime? expires = null)
    {
        var end = expires ?? DateTime.UtcNow.AddMinutes(10);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            IssuedAt = end.AddMinutes(-15),
            NotBefore = end.AddMinutes(-15),
            Expires = end,
            Subject = new ClaimsIdentity([new Claim("scp", scopes), new Claim("oid", "entra-user-1")]),
            SigningCredentials = new SigningCredentials(_entraKey, SecurityAlgorithms.RsaSha256),
        });
    }
}
