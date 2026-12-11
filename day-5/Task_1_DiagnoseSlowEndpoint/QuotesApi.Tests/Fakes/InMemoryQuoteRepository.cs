using QuotesApi.Models;
using QuotesApi.Repositories;

namespace QuotesApi.Tests.Fakes;

/// <summary>
/// Minimal in-memory IQuoteRepository so QuoteCreationService can be unit tested without a database.
/// Quote.Id has a private setter, so ids are the dictionary keys here.
/// </summary>
public sealed class InMemoryQuoteRepository : IQuoteRepository
{
    private readonly Dictionary<int, Quote> _quotes = [];
    private int _nextId;

    public IReadOnlyList<Quote> Saved => _quotes.Values.ToList();

    public Task<IReadOnlyList<Quote>> GetPagedAsync(int page, int size, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Quote>>(_quotes.Values.Skip((page - 1) * size).Take(size).ToList());

    public Task<Quote?> GetByIdAsync(int id, CancellationToken ct) =>
        Task.FromResult(_quotes.GetValueOrDefault(id));

    public Task<IReadOnlyList<Quote>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Quote>>(ids.Where(_quotes.ContainsKey).Select(id => _quotes[id]).ToList());
    public Task<Quote> AddAsync(Quote quote, CancellationToken ct)
    {
        _quotes[++_nextId] = quote;
        return Task.FromResult(quote);
    }

    public Task<bool> DeleteAsync(int id, CancellationToken ct) =>
        Task.FromResult(_quotes.Remove(id));
}
