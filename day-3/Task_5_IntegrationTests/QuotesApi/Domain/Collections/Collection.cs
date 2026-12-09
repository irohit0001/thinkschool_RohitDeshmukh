using System.Globalization;

namespace QuotesApi.Domain.Collections;

/// <summary>
/// Aggregate root: a named, curated set of quotes owned by a user.
/// All changes to Items go through AddItem / RemoveItem so the invariants always hold.
/// </summary>
public sealed class Collection
{
    public const int NameMinLength = 3;
    public const int NameMaxLength = 80;
    public const int OwnerIdMaxLength = 100;
    public const int MaxItems = 50;

    // A single user-visible character (e.g. a flag or family emoji) can take many UTF-16 units,
    // so the storage limit is larger than the character limit.
    public const int NameMaxStorageLength = NameMaxLength * 8;

    private readonly List<CollectionItem> _items = [];

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string OwnerId { get; private set; } = string.Empty;
    public IReadOnlyCollection<CollectionItem> Items => _items.AsReadOnly();

    /// <summary>
    /// Bumped on every change. Used as an optimistic concurrency token so two requests that
    /// loaded the same state can't both save (e.g. both passing the 50-item check).
    /// </summary>
    public int Version { get; private set; }

    // For EF Core materialization.
    private Collection() { }

    public static Collection Create(string? name, string? ownerId)
    {
        var collection = new Collection
        {
            Id = Guid.NewGuid(),
            Name = ValidateName(name),
            OwnerId = ValidateOwnerId(ownerId)
        };

        return collection;
    }

    public void Rename(string? name)
    {
        Name = ValidateName(name);
        Version++;
    }

    public void AddItem(int quoteId, DateTime addedAt)
    {
        if (_items.Any(i => i.QuoteId == quoteId))
        {
            throw new DomainException(
                DomainErrorCode.DuplicateQuote,
                $"Quote {quoteId} is already in this collection.");
        }

        if (_items.Count >= MaxItems)
        {
            throw new DomainException(
                DomainErrorCode.CollectionFull,
                $"A collection can hold at most {MaxItems} quotes.");
        }

        var utc = addedAt.Kind switch
        {
            DateTimeKind.Utc => addedAt,
            DateTimeKind.Local => addedAt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(addedAt, DateTimeKind.Utc)
        };

        _items.Add(new CollectionItem(quoteId, utc));
        Version++;
    }

    public void RemoveItem(int quoteId)
    {
        var item = _items.FirstOrDefault(i => i.QuoteId == quoteId)
            ?? throw new DomainException(
                DomainErrorCode.ItemNotFound,
                $"Quote {quoteId} is not in this collection.");

        _items.Remove(item);
        Version++;
    }

    private static string ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        var length = new StringInfo(trimmed).LengthInTextElements;

        if (length is < NameMinLength or > NameMaxLength || trimmed.Length > NameMaxStorageLength)
        {
            throw new DomainException(
                DomainErrorCode.InvalidName,
                $"Name must be between {NameMinLength} and {NameMaxLength} characters.");
        }

        return trimmed;
    }

    private static string ValidateOwnerId(string? ownerId)
    {
        var trimmed = ownerId?.Trim() ?? string.Empty;

        if (trimmed.Length == 0 || trimmed.Length > OwnerIdMaxLength)
        {
            throw new DomainException(
                DomainErrorCode.InvalidOwner,
                $"OwnerId is required and must be at most {OwnerIdMaxLength} characters.");
        }

        return trimmed;
    }
}
