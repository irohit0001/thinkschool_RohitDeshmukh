using QuotesApi.Domain;
using QuotesApi.Domain.Collections;
using QuotesApi.Infrastructure;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Application;

/// <summary>
/// Use cases for the Collection aggregate: load, call a method on the aggregate, save.
/// Every method that does I/O takes the caller's CancellationToken as its last parameter
/// (no default value, so a caller can't forget it) and passes it to every await below,
/// down to EF Core. When the client disconnects, the token from HttpContext.RequestAborted
/// cancels the SQL command that is running and no later step starts.
/// </summary>
public sealed class CollectionService(
    ICollectionRepository collections,
    IQuoteRepository quotes,
    IClock clock,
    ILogger<CollectionService> logger)
{
    public async Task<Collection> CreateAsync(string? name, string? ownerId, CancellationToken ct)
    {
        var collection = Collection.Create(name, ownerId);
        await collections.AddAsync(collection, ct);

        logger.LogInformation("Created collection {CollectionId}", collection.Id);
        return collection;
    }

    // No async/await here: there is nothing to do after the repository call, so its task is returned as is.
    public Task<Collection?> GetAsync(Guid id, CancellationToken ct) =>
        collections.GetByIdAsync(id, ct);

    public Task<bool> DeleteAsync(Guid id, CancellationToken ct) =>
        collections.DeleteAsync(id, ct);

    /// <summary>
    /// The quotes in a collection, in the order they were added. Quotes deleted since they were added are left out.
    /// Returns null when the collection does not exist.
    /// </summary>
    public async Task<IReadOnlyList<Quote>?> GetQuotesAsync(Guid id, CancellationToken ct)
    {
        using var activity = Telemetry.Source.StartActivity("get-collection-quotes");
        activity?.SetTag("collection.id", id);

        var collection = await collections.GetByIdAsync(id, ct);
        if (collection is null)
        {
            return null;
        }

        var items = collection.Items.OrderBy(i => i.AddedAt).ToList();
        activity?.SetTag("collection.item_count", items.Count);

        var result = new List<Quote>(items.Count);
        foreach (var item in items)
        {
            var quote = await quotes.GetByIdAsync(item.QuoteId, ct);
            if (quote is not null)
            {
                result.Add(quote);
            }
        }

        return result;
    }

    public async Task<Collection> AddItemAsync(Guid collectionId, int quoteId, CancellationToken ct)
    {
        var collection = await LoadAsync(collectionId, ct);

        // Cross-aggregate check belongs in the application layer, not inside the aggregate.
        if (await quotes.GetByIdAsync(quoteId, ct) is null)
        {
            throw new DomainException(DomainErrorCode.QuoteNotFound, $"Quote {quoteId} was not found.");
        }

        collection.AddItem(quoteId, clock.UtcNow.UtcDateTime);
        await collections.UpdateAsync(collection, ct);

        logger.LogInformation("Added quote {QuoteId} to collection {CollectionId}", quoteId, collectionId);
        return collection;
    }

    public async Task RemoveItemAsync(Guid collectionId, int quoteId, CancellationToken ct)
    {
        var collection = await LoadAsync(collectionId, ct);

        collection.RemoveItem(quoteId);
        await collections.UpdateAsync(collection, ct);

        logger.LogInformation("Removed quote {QuoteId} from collection {CollectionId}", quoteId, collectionId);
    }

    private async Task<Collection> LoadAsync(Guid id, CancellationToken ct) =>
        await collections.GetByIdAsync(id, ct)
        ?? throw new DomainException(DomainErrorCode.CollectionNotFound, $"Collection {id} was not found.");
}
