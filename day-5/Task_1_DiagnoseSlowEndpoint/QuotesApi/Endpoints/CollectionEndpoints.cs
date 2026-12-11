using System.Security.Claims;
using QuotesApi.Application;
using QuotesApi.Authorization;
using QuotesApi.Domain.Collections;

namespace QuotesApi.Endpoints;

/// <summary>
/// Endpoints only translate HTTP to a CollectionService call and back. The CancellationToken
/// parameter is bound to HttpContext.RequestAborted, so a client disconnect cancels the work
/// all the way down to the SQL command. Invariant violations surface as DomainException and
/// are mapped by DomainExceptionHandler; a cancelled request ends with 499 (see Program.cs).
/// </summary>
public static class CollectionEndpoints
{
    public static IEndpointRouteBuilder MapCollectionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/collections");

        group.MapPost("/", async Task<IResult> (
            CreateCollectionRequest request,
            ClaimsPrincipal user,
            CollectionService service,
            CancellationToken ct) =>
        {
            // The owner is the caller. It is never taken from the request body.
            var owner = user.GetOwnerKey();
            if (owner is null)
            {
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "The token has no subject to own a collection.");
            }

            var collection = await service.CreateAsync(request.Name, owner, ct);
            return Results.Created($"/api/collections/{collection.Id}", CollectionResponse.From(collection));
        }).RequireAuthorization(Policies.CanEditQuotes);

        group.MapGet("/{id:guid}", async Task<IResult> (
            Guid id,
            CollectionService service,
            CancellationToken ct) =>
        {
            var collection = await service.GetAsync(id, ct);
            return collection is null
                ? Results.NotFound()
                : Results.Ok(CollectionResponse.From(collection));
        });

        group.MapGet("/{id:guid}/quotes", async Task<IResult> (
            Guid id,
            CollectionService service,
            CancellationToken ct) =>
        {
            var quotes = await service.GetQuotesAsync(id, ct);
            return quotes is null ? Results.NotFound() : Results.Ok(quotes);
        });

        group.MapDelete("/{id:guid}", async Task<IResult> (
            Guid id,
            CollectionService service,
            CancellationToken ct) =>
        {
            var deleted = await service.DeleteAsync(id, ct);
            return deleted ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization(Policies.CanEditQuotes, Policies.CanModifyOwnCollection);

        group.MapPost("/{id:guid}/items", async Task<IResult> (
            Guid id,
            AddCollectionItemRequest request,
            CollectionService service,
            CancellationToken ct) =>
        {
            var collection = await service.AddItemAsync(id, request.QuoteId, ct);
            return Results.Ok(CollectionResponse.From(collection));
        }).RequireAuthorization(Policies.CanEditQuotes, Policies.CanModifyOwnCollection);

        group.MapDelete("/{id:guid}/items/{quoteId:int}", async Task<IResult> (
            Guid id,
            int quoteId,
            CollectionService service,
            CancellationToken ct) =>
        {
            await service.RemoveItemAsync(id, quoteId, ct);
            return Results.NoContent();
        }).RequireAuthorization(Policies.CanEditQuotes, Policies.CanModifyOwnCollection);

        return app;
    }
}

public sealed record CreateCollectionRequest(string? Name);

public sealed record AddCollectionItemRequest(int QuoteId);

public sealed record CollectionItemResponse(int QuoteId, DateTime AddedAt);

public sealed record CollectionResponse(
    Guid Id,
    string Name,
    IReadOnlyList<CollectionItemResponse> Items)
{
    public static CollectionResponse From(Collection collection) => new(
        collection.Id,
        collection.Name,
        collection.Items
            .OrderBy(i => i.AddedAt)
            .Select(i => new CollectionItemResponse(i.QuoteId, i.AddedAt))
            .ToList());
}
