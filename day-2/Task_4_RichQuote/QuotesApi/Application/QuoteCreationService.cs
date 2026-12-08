using QuotesApi.Domain;
using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Application;

/// <summary>
/// Creates quotes. Scoped because it depends on the scoped repository (and through it the
/// DbContext). The timestamp comes from the injected clock, never from DateTime.UtcNow.
/// Invariants are enforced by Quote.Create; a failed result is returned as-is and nothing is saved.
/// </summary>
public sealed class QuoteCreationService(IQuoteRepository quotes, IClock clock)
{
    public async Task<Result<Quote>> CreateAsync(string? author, string? text, CancellationToken ct)
    {
        var created = Quote.Create(author, text, clock.UtcNow);
        if (created.IsFailure)
        {
            return created;
        }

        return await quotes.AddAsync(created.Value, ct);
    }
}
