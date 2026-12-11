using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Domain;
using QuotesApi.Domain.Collections;

namespace QuotesApi.Repositories;

public sealed class CollectionRepository(
    QuotesDbContext db,
    ILogger<CollectionRepository> logger) : ICollectionRepository
{
    public async Task<Collection?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        // Tracked on purpose: callers load the aggregate to mutate it. Owned items load automatically.
        return await db.Collections.FirstOrDefaultAsync(c => c.Id == id, ct);
    }

    public async Task<IReadOnlyList<Collection>> GetContainingQuoteAsync(
        int quoteId,
        CancellationToken ct)
    {
        return await db.Collections
            .Where(c => c.Items.Any(i => i.QuoteId == quoteId))
            .ToListAsync(ct);
    }

    public async Task AddAsync(Collection collection, CancellationToken ct)
    {
        db.Collections.Add(collection);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Inserted collection {CollectionId} for owner {OwnerId}",
            collection.Id,
            collection.OwnerId);
    }

    public async Task UpdateAsync(Collection collection, CancellationToken ct)
    {
        // Do NOT call db.Update(collection): new CollectionItems already have their key
        // (CollectionId + QuoteId) set, so Update would mark them Modified instead of Added.
        // The aggregate is tracked from GetByIdAsync; DetectChanges picks up added/removed items.
        if (db.Entry(collection).State == EntityState.Detached)
        {
            throw new InvalidOperationException(
                "Collection must be loaded through this repository before it can be updated.");
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request saved this collection after we loaded it; our view is stale,
            // so the invariant checks we ran may no longer hold.
            throw new DomainException(
                DomainErrorCode.ConcurrencyConflict,
                "The collection was modified by another request. Reload and try again.");
        }
        catch (DbUpdateException ex) when (IsPrimaryKeyViolation(ex))
        {
            // Two requests raced to add the same quote: the aggregate check passed in both,
            // and the composite key (CollectionId, QuoteId) rejected the second insert.
            throw new DomainException(
                DomainErrorCode.DuplicateQuote,
                "This quote was just added to the collection by another request.");
        }

        logger.LogInformation(
            "Updated collection {CollectionId} ({ItemCount} items)",
            collection.Id,
            collection.Items.Count);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        var existing = await db.Collections.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (existing is null)
        {
            return false;
        }

        db.Collections.Remove(existing);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Deleted collection {CollectionId}", id);
        return true;
    }

    private const int SqlitePrimaryKeyConstraint = 1555; // SQLITE_CONSTRAINT_PRIMARYKEY
    private const int SqlServerPrimaryKeyViolation = 2627; // "Violation of PRIMARY KEY constraint"
    private const int SqlServerUniqueIndexViolation = 2601; // "Cannot insert duplicate key row ... unique index"

    private static bool IsPrimaryKeyViolation(DbUpdateException ex) => ex.InnerException switch
    {
        SqliteException { SqliteExtendedErrorCode: SqlitePrimaryKeyConstraint } => true,
        SqlException { Number: SqlServerPrimaryKeyViolation or SqlServerUniqueIndexViolation } => true,
        _ => false
    };
}
