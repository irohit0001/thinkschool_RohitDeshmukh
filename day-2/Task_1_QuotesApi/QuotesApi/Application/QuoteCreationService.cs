using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Application;

/// <summary>
/// Creates quotes. Scoped because it depends on the scoped repository (and through it the
/// DbContext). The timestamp comes from the injected clock, never from DateTime.UtcNow.
/// </summary>
public sealed class QuoteCreationService(IQuoteRepository quotes, IClock clock)
{
    public Task<Quote> CreateAsync(string author, string text, CancellationToken ct = default)
    {
        var quote = new Quote
        {
            Author = author.Trim(),
            Text = text.Trim(),
            // The model and database store a UTC DateTime; keep that contract unchanged.
            CreatedAt = clock.UtcNow.UtcDateTime
        };

        return quotes.AddAsync(quote, ct);
    }
}
