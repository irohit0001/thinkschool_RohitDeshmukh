using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests.Fakes;

/// <summary>
/// Minimal in-memory IQuoteRepository so QuoteCreationService can be unit tested without a database.
/// </summary>
public sealed class InMemoryQuoteRepository : IQuoteRepository
{
    private readonly List<Quote> _quotes = [];

    public IReadOnlyList<Quote> Saved => _quotes;

    public Task<IReadOnlyList<Quote>> GetPagedAsync(int page, int size, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Quote>>(_quotes.Skip((page - 1) * size).Take(size).ToList());

    public Task<Quote?> GetByIdAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(_quotes.FirstOrDefault(q => q.Id == id));

    public Task<Quote> AddAsync(Quote quote, CancellationToken ct = default)
    {
        quote.Id = _quotes.Count + 1;
        _quotes.Add(quote);
        return Task.FromResult(quote);
    }

    public Task<bool> DeleteAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(_quotes.RemoveAll(q => q.Id == id) > 0);
}
