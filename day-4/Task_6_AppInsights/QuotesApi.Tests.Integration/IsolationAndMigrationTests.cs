using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Endpoints;

namespace QuotesApi.Tests.Integration;

public class IsolationAndMigrationTests
{
    [Fact]
    public async Task Startup_AppliesEveryEfMigration_AndCreatesTheTables()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = factory.NewClient();
        await client.GetAsync("/api/quotes"); // forces the host to start (migrations run in Program)

        // Act
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var pending = await db.Database.GetPendingMigrationsAsync();
        var applied = await db.Database.GetAppliedMigrationsAsync();

        // Assert
        pending.Should().BeEmpty();
        applied.Should().NotBeEmpty();
        (await db.Quotes.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task TwoFactories_DoNotShareData()
    {
        // Arrange
        using var factoryA = new QuotesApiFactory();
        using var factoryB = new QuotesApiFactory();
        using var clientA = await factoryA.NewAuthenticatedClientAsync();
        using var clientB = factoryB.NewClient();
        await clientA.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Only in A"));

        // Act
        var inA = await clientA.GetFromJsonAsync<JsonElement>("/api/quotes");
        var inB = await clientB.GetFromJsonAsync<JsonElement>("/api/quotes");

        // Assert
        inA.GetArrayLength().Should().Be(1);
        inB.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task TokenFromOneFactory_IsRejectedByAnother()
    {
        // Arrange
        using var factoryA = new QuotesApiFactory();
        using var factoryB = new QuotesApiFactory();
        using var clientA = await factoryA.NewAuthenticatedClientAsync();
        using var clientB = factoryB.NewClient();
        clientB.DefaultRequestHeaders.Authorization = clientA.DefaultRequestHeaders.Authorization;

        // Act
        var response = await clientB.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello"));

        // Assert
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Unauthorized);
    }
}
