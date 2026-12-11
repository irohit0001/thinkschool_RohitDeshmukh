using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Domain;
using QuotesApi.Domain.Collections;
using QuotesApi.Repositories;
using QuotesApi.Endpoints;
using QuotesApi.Models;

namespace QuotesApi.Tests.Integration.SqlServer;

/// <summary>
/// The same app, on real SQL Server 2022. These tests target things SQLite cannot show: the SQL Server migrations,
/// collation, datetime precision and behaviour under concurrent requests.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class SqlServerTests(SqlServerFixture server)
{
    [Fact]
    public async Task Startup_AppliesTheSqlServerMigrations_AndTheServerReallyIsSqlServer()
    {
        // Arrange
        using var factory = new SqlServerApiFactory(server);
        using var client = factory.CreateClient();
        await client.GetAsync("/api/quotes"); // starts the host, which migrates

        // Act
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var applied = await db.Database.GetAppliedMigrationsAsync();
        var pending = await db.Database.GetPendingMigrationsAsync();

        // Assert
        db.Database.ProviderName.Should().Be("Microsoft.EntityFrameworkCore.SqlServer");
        applied.Should().Contain(m => m.EndsWith("InitialSqlServer"));
        pending.Should().BeEmpty();
    }

    [Fact]
    public async Task PostQuote_OnSqlServer_Returns201_AndReadsBackWithTheSameTimestamp()
    {
        // Arrange
        using var factory = new SqlServerApiFactory(server);
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var created = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello"));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var read = await client.GetFromJsonAsync<JsonElement>($"/api/quotes/{id}");

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        read.GetProperty("createdAt").GetDateTime().Should().Be(factory.StartTime.UtcDateTime);
    }

    [Fact]
    public async Task CollectionItem_AddedAtWithSubMillisecondTicks_SurvivesTheRoundTripExactly()
    {
        // Arrange: datetime2 keeps 100 ns ticks; the older datetime type would round to 3 ms.
        using var factory = new SqlServerApiFactory(server);
        using var client = await factory.NewAuthenticatedClientAsync();
        var collectionId = (await (await client.PostAsJsonAsync("/api/collections", new CreateCollectionRequest("Favourites")))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var quoteId = (await (await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello")))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var moment = factory.StartTime.AddTicks(1234567 % TimeSpan.TicksPerSecond + 1);
        factory.Clock.UtcNow = moment;

        // Act
        await client.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(quoteId));
        var read = await client.GetFromJsonAsync<JsonElement>($"/api/collections/{collectionId}");

        // Assert
        read.GetProperty("items")[0].GetProperty("addedAt").GetDateTime().Should().Be(moment.UtcDateTime);
    }

    [Fact]
    public async Task UsersEmailIndex_IsCaseInsensitiveOnSqlServer_SoDifferentCasingIsADuplicate()
    {
        // Arrange: SQLite compares text case-sensitively, SQL Server's default collation does not.
        using var factory = new SqlServerApiFactory(server);
        using var client = factory.CreateClient();
        await client.GetAsync("/api/quotes");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        db.Users.Add(new User { Email = "ada@example.com", PasswordHash = "x", Scopes = "" });
        await db.SaveChangesAsync();
        db.Users.Add(new User { Email = "ADA@EXAMPLE.COM", PasswordHash = "x", Scopes = "" });

        // Act
        var act = () => db.SaveChangesAsync();

        // Assert
        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Login_EmailInDifferentCase_StillSignsIn()
    {
        // Arrange
        using var factory = new SqlServerApiFactory(server);
        await factory.CreateClient().GetAsync("/api/quotes");
        await factory.SeedUserAsync("ada@example.com");
        using var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = "ADA@Example.com", password = SqlServerApiFactory.Password });

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_SameTokenSentFiveTimesAtOnce_ExactlyOneSucceeds()
    {
        // Arrange: this is the transaction-isolation case. Reuse detection must hold on SQL Server's locking, not just SQLite's.
        using var factory = new SqlServerApiFactory(server);
        await factory.SeedUserAsync();
        using var client = factory.CreateClient();
        var (_, refresh) = await factory.LoginAsync(client);

        // Act
        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = refresh })));

        // Assert
        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).Should().Be(4);
    }

    [Fact]
    public async Task AddItem_ManyAtOnceToTheSameCollection_NothingIsLostOrDuplicated()
    {
        // Arrange: optimistic concurrency (Version) on real SQL Server.
        using var factory = new SqlServerApiFactory(server);
        using var client = await factory.NewAuthenticatedClientAsync();
        var collectionId = (await (await client.PostAsJsonAsync("/api/collections", new CreateCollectionRequest("Favourites")))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var quoteIds = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            var q = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", $"Quote {i}"));
            quoteIds.Add((await q.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32());
        }

        // Act
        var responses = await Task.WhenAll(quoteIds.Select(id =>
            client.PostAsJsonAsync($"/api/collections/{collectionId}/items", new AddCollectionItemRequest(id))));
        var read = await client.GetFromJsonAsync<JsonElement>($"/api/collections/{collectionId}");

        // Assert: every request is either saved (200) or cleanly rejected (409); the stored count equals the saved count.
        responses.Select(r => r.StatusCode).Should().OnlyContain(s => s == HttpStatusCode.OK || s == HttpStatusCode.Conflict);
        read.GetProperty("items").GetArrayLength().Should().Be(responses.Count(r => r.StatusCode == HttpStatusCode.OK));
    }

    [Fact]
    public async Task SoftDeletedQuote_IsInvisibleOnSqlServer_ButTheRowStillExists()
    {
        // Arrange
        using var factory = new SqlServerApiFactory(server);
        using var client = await factory.NewAuthenticatedClientAsync();
        var id = (await (await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Hello")))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        // Act
        var deleted = await client.DeleteAsync($"/api/quotes/{id}");
        var get = await client.GetAsync($"/api/quotes/{id}");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        var rowStillThere = await db.Quotes.IgnoreQueryFilters().AnyAsync(q => q.Id == id && q.IsDeleted);

        // Assert
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        rowStillThere.Should().BeTrue();
    }

    [Fact]
    public async Task TwoFactories_GetTwoSeparateDatabasesInTheSameContainer()
    {
        // Arrange
        using var a = new SqlServerApiFactory(server);
        using var b = new SqlServerApiFactory(server);
        using var clientA = await a.NewAuthenticatedClientAsync();
        using var clientB = b.CreateClient();
        await clientA.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada", "Only in A"));

        // Act
        var inA = await clientA.GetFromJsonAsync<JsonElement>("/api/quotes");
        var inB = await clientB.GetFromJsonAsync<JsonElement>("/api/quotes");

        // Assert
        inA.GetArrayLength().Should().Be(1);
        inB.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task TwoStaleCopiesAddingSameQuote_SecondSaveThrowsDuplicateQuote_NotARawDatabaseError()
    {
        // Arrange: two requests load the same collection, both pass the "already in it?" check, both save.
        // SQL Server reports the clash as SqlException 2627; the repository must translate it like the SQLite one.
        using var factory = new SqlServerApiFactory(server);
        using var client = factory.CreateClient();
        await client.GetAsync("/api/quotes"); // starts the host, which migrates
        Guid id;
        using (var scope = factory.Services.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<ICollectionRepository>();
            var collection = Collection.Create("Favourites", "local|1");
            await repo.AddAsync(collection, default);
            id = collection.Id;
        }

        using var scopeA = factory.Services.CreateScope();
        using var scopeB = factory.Services.CreateScope();
        var repoA = scopeA.ServiceProvider.GetRequiredService<ICollectionRepository>();
        var repoB = scopeB.ServiceProvider.GetRequiredService<ICollectionRepository>();
        var a = (await repoA.GetByIdAsync(id, default))!;
        var b = (await repoB.GetByIdAsync(id, default))!;
        a.AddItem(42, factory.StartTime.UtcDateTime);
        b.AddItem(42, factory.StartTime.UtcDateTime);
        await repoA.UpdateAsync(a, default);

        // Act
        var act = () => repoB.UpdateAsync(b, default);

        // Assert
        var thrown = await act.Should().ThrowAsync<DomainException>();
        thrown.Which.Code.Should().Be(DomainErrorCode.DuplicateQuote);
    }
}
