using QuotesApi.Application;
using QuotesApi.Domain.Collections;
using QuotesApi.Repositories;

namespace QuotesApi.Endpoints;

public sealed class CollectionEndpointsLogCategory;

/// <summary>
/// Endpoints only orchestrate: load the aggregate, call a method on it, save it.
/// Invariants (name length, max items, no duplicates) live in <see cref="Collection"/>;
/// violations surface as DomainException and are mapped by DomainExceptionHandler.
/// </summary>
public static class CollectionEndpoints
{
    public static IEndpointRouteBuilder MapCollectionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/collections");

        group.MapPost("/", async Task<IResult> (
            CreateCollectionRequest request,
            ICollectionRepository collections,
            ILogger<CollectionEndpointsLogCategory> logger,
            CancellationToken ct) =>
        {
            var collection = Collection.Create(request.Name, request.OwnerId);

            await collections.AddAsync(collection, ct);
            logger.LogInformation("POST /api/collections created {CollectionId}", collection.Id);

            return Results.Created(
                $"/api/collections/{collection.Id}",
                CollectionResponse.From(collection));
        });

        group.MapGet("/{id:guid}", async Task<IResult> (
            Guid id,
            ICollectionRepository collections,
            CancellationToken ct) =>
        {
            var collection = await collections.GetByIdAsync(id, ct);

            return collection is null
                ? Results.NotFound()
                : Results.Ok(CollectionResponse.From(collection));
        });

        group.MapDelete("/{id:guid}", async Task<IResult> (
            Guid id,
            ICollectionRepository collections,
            CancellationToken ct) =>
        {
            var deleted = await collections.DeleteAsync(id, ct);
            return deleted ? Results.NoContent() : Results.NotFound();
        });

        group.MapPost("/{id:guid}/items", async Task<IResult> (
            Guid id,
            AddCollectionItemRequest request,
            ICollectionRepository collections,
            IQuoteRepository quotes,
            IClock clock,
            ILogger<CollectionEndpointsLogCategory> logger,
            CancellationToken ct) =>
        {
            var collection = await collections.GetByIdAsync(id, ct);
            if (collection is null)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not found",
                    detail: $"Collection {id} was not found.");
            }

            // Cross-aggregate check belongs in the application layer, not inside the aggregate.
            if (await quotes.GetByIdAsync(request.QuoteId, ct) is null)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not found",
                    detail: $"Quote {request.QuoteId} was not found.");
            }

            collection.AddItem(request.QuoteId, clock.UtcNow.UtcDateTime);
            await collections.UpdateAsync(collection, ct);

            logger.LogInformation(
                "Added quote {QuoteId} to collection {CollectionId}",
                request.QuoteId,
                id);

            return Results.Ok(CollectionResponse.From(collection));
        });

        group.MapDelete("/{id:guid}/items/{quoteId:int}", async Task<IResult> (
            Guid id,
            int quoteId,
            ICollectionRepository collections,
            ILogger<CollectionEndpointsLogCategory> logger,
            CancellationToken ct) =>
        {
            var collection = await collections.GetByIdAsync(id, ct);
            if (collection is null)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status404NotFound,
                    title: "Not found",
                    detail: $"Collection {id} was not found.");
            }

            collection.RemoveItem(quoteId);
            await collections.UpdateAsync(collection, ct);

            logger.LogInformation(
                "Removed quote {QuoteId} from collection {CollectionId}",
                quoteId,
                id);

            return Results.NoContent();
        });

        return app;
    }
}

public sealed record CreateCollectionRequest(string? Name, string? OwnerId);

public sealed record AddCollectionItemRequest(int QuoteId);

public sealed record CollectionItemResponse(int QuoteId, DateTime AddedAt);

public sealed record CollectionResponse(
    Guid Id,
    string Name,
    string OwnerId,
    IReadOnlyList<CollectionItemResponse> Items)
{
    public static CollectionResponse From(Collection collection) => new(
        collection.Id,
        collection.Name,
        collection.OwnerId,
        collection.Items
            .OrderBy(i => i.AddedAt)
            .Select(i => new CollectionItemResponse(i.QuoteId, i.AddedAt))
            .ToList());
}
