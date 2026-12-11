using QuotesApi.Infrastructure;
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
    public async Task<bool> DeleteAsync(int quoteId, CancellationToken ct)
    {
        // One span around the whole cross-aggregate operation: its EF spans nest under it, so a slow delete shows
        // whether the time went to finding collections, updating them or the delete itself.
        using var activity = Telemetry.Source.StartActivity("delete-quote");
        activity?.SetTag("quote.id", quoteId);

        if (await quotes.GetByIdAsync(quoteId, ct) is null)
        {
            activity?.SetTag("quote.found", false);
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var containing = await collections.GetContainingQuoteAsync(quoteId, ct);
        foreach (var collection in containing)
        {
            collection.RemoveItem(quoteId);
            await collections.UpdateAsync(collection, ct);
        }

        activity?.SetTag("quote.collections_affected", containing.Count);

        var deleted = await quotes.DeleteAsync(quoteId, ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation(
            "Deleted quote {QuoteId} and removed it from {CollectionCount} collections",
            quoteId,
            containing.Count);

        return deleted;
    }
}
