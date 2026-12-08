namespace QuotesApi.Domain;

public enum DomainErrorCode
{
    InvalidName,
    InvalidOwner,
    InvalidAuthor,
    InvalidText,
    CollectionFull,
    DuplicateQuote,
    ItemNotFound,
    CollectionNotFound,
    QuoteNotFound,
    ConcurrencyConflict
}

/// <summary>
/// Thrown by aggregates when an operation would break one of their invariants.
/// Carries a code so the web layer can map it to an HTTP status without the domain knowing about HTTP.
/// </summary>
public sealed class DomainException(DomainErrorCode code, string message) : Exception(message)
{
    public DomainErrorCode Code { get; } = code;
}
