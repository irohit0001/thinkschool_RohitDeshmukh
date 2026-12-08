using QuotesApi.Models;

namespace QuotesApi.Repositories;

public interface IQuoteRepository
{
    Task<IReadOnlyList<Quote>> GetPagedAsync(int page, int size, CancellationToken ct = default);
    Task<Quote?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Quote> AddAsync(Quote quote, CancellationToken ct = default);
    Task<bool> DeleteAsync(int id, CancellationToken ct = default);
}