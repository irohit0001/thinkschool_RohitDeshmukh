using QuotesApi.Application;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Endpoints;

public sealed class QuoteEndpointsLogCategory;

public static class QuoteEndpoints
{
    public static IEndpointRouteBuilder MapQuoteEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/quotes");
        group.MapGet("/", async Task<IResult> (
            IQuoteRepository repository,
            ILogger<QuoteEndpointsLogCategory> logger,
            CancellationToken ct,
            int page = 1,
            int size = 10) =>
        {
            var quotes = await repository.GetPagedAsync(page, size, ct);
            logger.LogInformation(
                "GET /api/quotes returned {Count} quotes (page={Page}, size={Size})",
                quotes.Count,
                page,
                size);

            return Results.Ok(quotes);
        });

        group.MapPost("/", async Task<IResult> (
            QuoteInputRequest request,
            IQuoteRepository repository,
            ILogger<QuoteEndpointsLogCategory> logger,
            CancellationToken ct) =>
        {
            var errors = new Dictionary<string, string[]>();

            if (string.IsNullOrWhiteSpace(request.Author))
            {
                errors[nameof(request.Author)] = ["Author is required and cannot be blank."];
            }

            if (string.IsNullOrWhiteSpace(request.Text))
            {
                errors[nameof(request.Text)] = ["Text is required and cannot be blank."];
            }

            if (errors.Count > 0)
            {
                logger.LogWarning("Rejected invalid POST /api/quotes payload");
                return Results.ValidationProblem(errors);
            }

            var quote = new Quote
            {
                Author = request.Author.Trim(),
                Text = request.Text.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            var created = await repository.AddAsync(quote, ct);
            logger.LogInformation("POST /api/quotes created quote {QuoteId}", created.Id);

            return Results.Created($"/api/quotes/{created.Id}", created);
        });

        group.MapGet("/{id:int}", async Task<IResult> (
            int id,
            IQuoteRepository repository,
            ILogger<QuoteEndpointsLogCategory> logger,
            CancellationToken ct) =>
        {
            var quote = await repository.GetByIdAsync(id, ct);
            if (quote is null)
            {
                logger.LogInformation("GET /api/quotes/{QuoteId} not found", id);
                return Results.NotFound();
            }

            return Results.Ok(quote);
        });

        group.MapDelete("/{id:int}", async Task<IResult> (
            int id,
            QuoteDeletionService deletion,
            ILogger<QuoteEndpointsLogCategory> logger,
            CancellationToken ct) =>
        {
            var deleted = await deletion.DeleteAsync(id, ct);
            if (!deleted)
            {
                logger.LogInformation("DELETE /api/quotes/{QuoteId} not found", id);
                return Results.NotFound();
            }

            logger.LogInformation("DELETE /api/quotes/{QuoteId} succeeded", id);
            return Results.NoContent();
        });

        return app;
    }
}

public sealed record QuoteInputRequest(string? Author, string? Text);