using QuotesApi.Domain;

namespace QuotesApi.Models;

/// <summary>
/// A quote. Invariants, enforced by <see cref="Create"/> and kept by private setters:
/// <list type="bullet">
/// <item>Author is 1-200 characters after trimming.</item>
/// <item>Text is 1-1000 characters after trimming.</item>
/// <item>Once created, Author, Text and CreatedAt never change. The only state change is a soft delete.</item>
/// </list>
/// </summary>
public class Quote
{
    public const int AuthorMaxLength = 200;
    public const int TextMaxLength = 1000;

    public int Id { get; private set; }
    public string Author { get; private set; } = string.Empty;
    // Immutable after creation: no setter outside Create, and no SetText method.
    public string Text { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
    public bool IsDeleted { get; private set; }

    // For EF Core materialization.
    private Quote() { }

    /// <summary>
    /// Creates a quote stamped with the current UTC time. Use the overload taking
    /// <c>createdAt</c> when the caller must control the timestamp (tests, injected clock).
    /// </summary>
    public static Result<Quote> Create(string? author, string? text) =>
        Create(author, text, DateTimeOffset.UtcNow);

    /// <summary>
    /// Creates a quote, trimming author and text. Returns the quote, or every broken rule at once
    /// (so a caller can report a bad author and a bad text in the same response). Never throws for
    /// bad input.
    /// </summary>
    public static Result<Quote> Create(string? author, string? text, DateTimeOffset createdAt)
    {
        var trimmedAuthor = author?.Trim() ?? string.Empty;
        var trimmedText = text?.Trim() ?? string.Empty;

        var errors = new List<DomainError>(2);
        AddLengthError(errors, trimmedAuthor, AuthorMaxLength, nameof(Author), DomainErrorCode.InvalidAuthor);
        AddLengthError(errors, trimmedText, TextMaxLength, nameof(Text), DomainErrorCode.InvalidText);

        if (errors.Count > 0)
        {
            return Result<Quote>.Failure(errors);
        }

        return new Quote
        {
            Author = trimmedAuthor,
            Text = trimmedText,
            CreatedAt = createdAt.UtcDateTime
        };
    }

    /// <summary>Soft delete. Idempotent: returns true only when this call changed the state.</summary>
    public bool Delete()
    {
        if (IsDeleted)
        {
            return false;
        }

        IsDeleted = true;
        return true;
    }

    private static void AddLengthError(
        List<DomainError> errors,
        string value,
        int maxLength,
        string field,
        DomainErrorCode code)
    {
        if (value.Length == 0)
        {
            errors.Add(new DomainError(code, $"{field} is required and cannot be blank.", field));
        }
        else if (value.Length > maxLength)
        {
            errors.Add(new DomainError(
                code,
                $"{field} must be at most {maxLength} characters (got {value.Length}).",
                field));
        }
    }
}
