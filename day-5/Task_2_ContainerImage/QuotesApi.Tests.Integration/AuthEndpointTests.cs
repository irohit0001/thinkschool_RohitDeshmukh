using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace QuotesApi.Tests.Integration;

public class AuthEndpointTests
{
    [Fact]
    public async Task Login_CorrectCredentials_ReturnsAccessAndRefreshTokens()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        await factory.SeedUserAsync();
        using var client = factory.NewClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = QuotesApiFactory.Email, password = QuotesApiFactory.Password });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("access_token").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("refresh_token").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("expires_in").GetInt32().Should().Be(900);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401ProblemDetails()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        await factory.SeedUserAsync();
        using var client = factory.NewClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = QuotesApiFactory.Email, password = "nope" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task Login_MissingFields_Returns400WithBothFieldErrors()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = "", password = "" });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        errors.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("Email", "Password");
    }

    [Fact]
    public async Task Refresh_ValidToken_ReturnsNewPair_AndTheOldTokenIsDead()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        await factory.SeedUserAsync();
        using var client = factory.NewClient();
        var (_, refresh) = await factory.LoginAsync(client);

        // Act
        var first = await client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = refresh });
        var replay = await client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = refresh });

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_AfterTheTokenExpires_Returns401()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        await factory.SeedUserAsync();
        using var client = factory.NewClient();
        var (_, refresh) = await factory.LoginAsync(client);
        factory.Clock.UtcNow = factory.StartTime.AddDays(8);

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = refresh });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_ThenRefresh_Returns401()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        await factory.SeedUserAsync();
        using var client = factory.NewClient();
        var (_, refresh) = await factory.LoginAsync(client);

        // Act
        var logout = await client.PostAsJsonAsync("/api/auth/logout", new { refresh_token = refresh });
        var refreshed = await client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = refresh });

        // Assert
        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);
        refreshed.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
