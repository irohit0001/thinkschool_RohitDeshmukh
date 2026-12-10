using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Infrastructure;

/// <summary>
/// The "Paging" section: how many quotes GET /api/quotes returns when the caller does not say, and the most
/// it will ever return. Read through IOptionsSnapshot, so a change to appsettings.json applies to the next
/// request without a restart (handy when a big page turns out to hurt the database).
/// </summary>
public sealed record PagingOptions
{
    public const string SectionName = "Paging";

    [Range(1, 1000)] public int DefaultPageSize { get; init; } = 10;
    [Range(1, 1000)] public int MaxPageSize { get; init; } = 100;

    /// <summary>The page size to use: the caller's, or the default, never above the maximum or below 1.</summary>
    public int Resolve(int? requested) => Math.Clamp(requested ?? DefaultPageSize, 1, MaxPageSize);
}
