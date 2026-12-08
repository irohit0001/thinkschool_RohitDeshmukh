using QuotesApi.Data;
using QuotesApi.Repositories;

namespace QuotesApi.Application;

/// <summary>
/// Deleting a quote spans two aggregates: the Quote itself and every Collection that references it.
/// Collections are changed only through their root (RemoveItem), and everything commits or
/// rolls back together.
/// </summary>
public sealed class QuoteDeletionService(
    QuotesDbContext db,
    IQuoteRepository quotes,
    ICollectionRepository collections,
    ILogger<QuoteDeletionService> logger)
{
    public async Task<bool> DeleteAsync(int quoteId, CancellationToken ct = default)
    {
        if (await quotes.GetByIdAsync(quoteId, ct) is null)
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var containing = await collections.GetContainingQuoteAsync(quoteId, ct);
        foreach (var collection in containing)
        {
            collection.RemoveItem(quoteId);
            await collections.UpdateAsync(collection, ct);
        }

        var deleted = await quotes.DeleteAsync(quoteId, ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation(
            "Deleted quote {QuoteId} and removed it from {CollectionCount} collections",
            quoteId,
            containing.Count);

        return deleted;
    }
}
