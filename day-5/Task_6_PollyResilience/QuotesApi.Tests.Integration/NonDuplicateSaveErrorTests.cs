using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using QuotesApi.Data;
using QuotesApi.Domain;
using QuotesApi.Domain.Collections;
using QuotesApi.Repositories;

namespace QuotesApi.Tests.Integration;

/// <summary>
/// The repository turns a duplicate-key error into a friendly DuplicateQuote. Any OTHER database failure
/// (disk full, lost connection, a different constraint) must not be dressed up as "already in the collection":
/// it has to reach the caller unchanged so it is logged and returned as a 500.
/// </summary>
public class NonDuplicateSaveErrorTests
{
    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        public Exception? FailWith { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            FailWith is { } ex ? throw ex : ValueTask.FromResult(result);
    }

    [Fact]
    public async Task UpdateAsync_DatabaseErrorThatIsNotADuplicateKey_IsRethrownUnchanged()
    {
        // Arrange: a real SQLite database, and an interceptor that makes the next save fail.
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var interceptor = new FailingSaveInterceptor();
        var options = new DbContextOptionsBuilder<QuotesDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptor)
            .Options;
        await using var db = new QuotesDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var repository = new CollectionRepository(db, NullLogger<CollectionRepository>.Instance);

        var collection = Collection.Create("Favourites", "local|1");
        await repository.AddAsync(collection, default);
        collection.AddItem(7, DateTime.UtcNow);

        // SQLITE_FULL (13): a real database error, but not a primary-key violation (1555).
        var diskFull = new DbUpdateException("save failed", new SqliteException("database or disk is full", 13, 13));
        interceptor.FailWith = diskFull;

        // Act
        var act = () => repository.UpdateAsync(collection, default);

        // Assert: the original exception comes out, not a DomainException(DuplicateQuote).
        (await act.Should().ThrowAsync<DbUpdateException>()).Which.Should().BeSameAs(diskFull);
    }
}
