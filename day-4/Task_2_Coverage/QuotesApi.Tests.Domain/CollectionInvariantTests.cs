using FluentAssertions;
using QuotesApi.Domain;
using QuotesApi.Domain.Collections;

namespace QuotesApi.Tests.Domain;

/// <summary>
/// Invariants of the Collection aggregate. Pure in-memory tests: no DbContext, no fixtures,
/// no setup methods. Each test arranges the aggregate, acts, and asserts the throw (checking
/// the error code, so the test fails if a different rule is the one that throws) or the state.
/// </summary>
public class CollectionInvariantTests
{
    private static readonly DateTime AddedAt = new(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_WithEmptyName_Throws(string? name)
    {
        var act = () => Collection.Create(name, "owner-1");

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.InvalidName);
    }

    [Fact]
    public void Create_WithNameLongerThan80Chars_Throws()
    {
        var act = () => Collection.Create(new string('a', 81), "owner-1");

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.InvalidName);
    }

    [Fact]
    public void Create_WithNameOfExactly80Chars_Succeeds()
    {
        var collection = Collection.Create(new string('a', 80), "owner-1");

        collection.Name.Should().HaveLength(80);
    }

    [Fact]
    public void AddItem_51stItem_Throws()
    {
        var collection = Collection.Create("Favourites", "owner-1");
        for (var quoteId = 1; quoteId <= 50; quoteId++) collection.AddItem(quoteId, AddedAt);

        var act = () => collection.AddItem(51, AddedAt);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.CollectionFull);
        collection.Items.Should().HaveCount(50);
    }

    [Fact]
    public void AddItem_DuplicateQuoteId_Throws()
    {
        var collection = Collection.Create("Favourites", "owner-1");
        collection.AddItem(7, AddedAt);

        var act = () => collection.AddItem(7, AddedAt);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.DuplicateQuote);
        collection.Items.Should().ContainSingle();
    }

    [Fact]
    public void RemoveItem_NotInCollection_Throws()
    {
        var collection = Collection.Create("Favourites", "owner-1");

        var act = () => collection.RemoveItem(42);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.ItemNotFound);
    }

    [Fact]
    public void AddThenRemove_LeavesZeroItems()
    {
        var collection = Collection.Create("Favourites", "owner-1");

        collection.AddItem(7, AddedAt);
        collection.RemoveItem(7);

        collection.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_WithoutOwner_Throws(string? ownerId)
    {
        var act = () => Collection.Create("Favourites", ownerId);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.InvalidOwner);
    }

    [Fact]
    public void Create_WithOwnerLongerThanTheLimit_Throws()
    {
        var act = () => Collection.Create("Favourites", new string('o', Collection.OwnerIdMaxLength + 1));

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.InvalidOwner);
    }

    // Stored timestamps are read back as UTC, so a local time must be converted, not just relabelled.
    [Fact]
    public void AddItem_WithLocalTime_StoresTheSameInstantInUtc()
    {
        var local = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Local);
        var collection = Collection.Create("Favourites", "owner-1");

        collection.AddItem(7, local);

        var stored = collection.Items.Single().AddedAt;
        stored.Kind.Should().Be(DateTimeKind.Utc);
        stored.Should().Be(local.ToUniversalTime());
    }

    // An unspecified kind is treated as already being UTC (the clock the app uses is UTC).
    [Fact]
    public void AddItem_WithUnspecifiedKind_IsTreatedAsUtcWithoutShiftingTheTime()
    {
        var unspecified = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Unspecified);
        var collection = Collection.Create("Favourites", "owner-1");

        collection.AddItem(7, unspecified);

        var stored = collection.Items.Single().AddedAt;
        stored.Kind.Should().Be(DateTimeKind.Utc);
        stored.Should().Be(new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc));
    }
}
