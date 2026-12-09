namespace QuotesApi.Domain.Collections;

/// <summary>
/// Immutable value object: a reference to a Quote (by id only) and when it was added.
/// </summary>
public sealed record CollectionItem(int QuoteId, DateTime AddedAt);
