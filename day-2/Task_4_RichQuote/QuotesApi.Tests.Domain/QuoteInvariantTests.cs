using FluentAssertions;
using QuotesApi.Domain;
using QuotesApi.Models;

namespace QuotesApi.Tests.Domain;

/// <summary>
/// Invariants of the Quote entity. Pure in-memory tests: Quote.Create returns a Result,
/// so we assert on the value or on the returned errors, never on a throw.
/// </summary>
public class QuoteInvariantTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    // ---- Two-argument factory ----

    [Fact]
    public void Create_WithoutTimestamp_StampsCurrentUtcTime()
    {
        var before = DateTime.UtcNow;

        var result = Quote.Create("  Ada  ", "  Some text  ");

        result.IsSuccess.Should().BeTrue();
        result.Value.Author.Should().Be("Ada");
        result.Value.Text.Should().Be("Some text");
        result.Value.CreatedAt.Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTime.UtcNow);
    }

    [Fact]
    public void Create_WithoutTimestamp_EnforcesTheSameRules()
    {
        var result = Quote.Create("Ada", new string('x', 1001));

        result.IsFailure.Should().BeTrue();
        result.Errors.Should().ContainSingle(e => e.Code == DomainErrorCode.InvalidText);
    }

    // ---- Text: 1-1000 chars ----

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    public void Create_WithTextAtBoundary_Succeeds(int length)
    {
        var result = Quote.Create("Ada", new string('x', length), CreatedAt);

        result.IsSuccess.Should().BeTrue();
        result.Value.Text.Should().HaveLength(length);
    }

    [Fact]
    public void Create_WithTextLongerThan1000Chars_ReturnsInvalidText()
    {
        var result = Quote.Create("Ada", new string('x', 1001), CreatedAt);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(DomainErrorCode.InvalidText);
        result.Error.Field.Should().Be(nameof(Quote.Text));
        result.Error.Message.Should().Contain("1000").And.Contain("1001");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n ")]
    [InlineData(null)]
    public void Create_WithBlankText_ReturnsInvalidText(string? text)
    {
        var result = Quote.Create("Ada", text, CreatedAt);

        result.Errors.Should().ContainSingle()
            .Which.Code.Should().Be(DomainErrorCode.InvalidText);
    }

    [Fact]
    public void Create_LengthIsMeasuredAfterTrimming()
    {
        var result = Quote.Create("Ada", "  " + new string('x', 1000) + "  ", CreatedAt);

        result.IsSuccess.Should().BeTrue();
        result.Value.Text.Should().HaveLength(1000);
    }

    // ---- Author: 1-200 chars ----

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public void Create_WithAuthorAtBoundary_Succeeds(int length)
    {
        var result = Quote.Create(new string('a', length), "Some text", CreatedAt);

        result.IsSuccess.Should().BeTrue();
        result.Value.Author.Should().HaveLength(length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_WithBlankAuthor_ReturnsInvalidAuthor(string? author)
    {
        var result = Quote.Create(author, "Some text", CreatedAt);

        result.Errors.Should().ContainSingle()
            .Which.Should().Match<DomainError>(e =>
                e.Code == DomainErrorCode.InvalidAuthor && e.Field == nameof(Quote.Author));
    }

    [Fact]
    public void Create_WithAuthorLongerThan200Chars_ReturnsInvalidAuthor()
    {
        var result = Quote.Create(new string('a', 201), "Some text", CreatedAt);

        result.Error.Code.Should().Be(DomainErrorCode.InvalidAuthor);
    }

    // ---- Result shape ----

    [Fact]
    public void Create_WithBadAuthorAndBadText_ReturnsBothErrors()
    {
        var result = Quote.Create(" ", new string('x', 1001), CreatedAt);

        result.Errors.Select(e => e.Code).Should().BeEquivalentTo(
            [DomainErrorCode.InvalidAuthor, DomainErrorCode.InvalidText]);
    }

    [Fact]
    public void Create_DoesNotThrowForBadInput()
    {
        var act = () => Quote.Create(null, null, CreatedAt);

        act.Should().NotThrow();
    }

    [Fact]
    public void Create_Failure_ValueAccessThrows()
    {
        var result = Quote.Create(null, "Some text", CreatedAt);

        var act = () => result.Value;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Create_TrimsAuthorAndText_AndStampsUtcTime()
    {
        var local = new DateTimeOffset(2026, 12, 8, 15, 30, 0, TimeSpan.FromHours(5.5));

        var quote = Quote.Create("  Ada  ", "  Some text  ", local).Value;

        quote.Author.Should().Be("Ada");
        quote.Text.Should().Be("Some text");
        quote.CreatedAt.Should().Be(CreatedAt.UtcDateTime);
        quote.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        quote.IsDeleted.Should().BeFalse();
    }

    // ---- Immutability and soft delete ----

    [Fact]
    public void Delete_SetsFlag_AndDoesNotChangeContent()
    {
        var quote = Quote.Create("Ada", "Some text", CreatedAt).Value;

        quote.Delete().Should().BeTrue();

        quote.IsDeleted.Should().BeTrue();
        quote.Author.Should().Be("Ada");
        quote.Text.Should().Be("Some text");
    }

    [Fact]
    public void Delete_IsIdempotent()
    {
        var quote = Quote.Create("Ada", "Some text", CreatedAt).Value;
        quote.Delete();

        quote.Delete().Should().BeFalse();
        quote.IsDeleted.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(Quote.Text))]
    [InlineData(nameof(Quote.Author))]
    [InlineData(nameof(Quote.CreatedAt))]
    [InlineData(nameof(Quote.IsDeleted))]
    [InlineData(nameof(Quote.Id))]
    public void Property_SetterIsPrivate(string property)
    {
        var setter = typeof(Quote).GetProperty(property)!.SetMethod;

        setter.Should().NotBeNull();
        setter!.IsPrivate.Should().BeTrue();
    }

    [Fact]
    public void Quote_HasNoPublicConstructor()
    {
        typeof(Quote).GetConstructors().Should().BeEmpty();
    }
}
