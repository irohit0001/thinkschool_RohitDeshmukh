using QuotesApi.Domain;
using QuotesApi.Models;

namespace QuotesApi.Tests.Unit.Domain;

public class QuoteTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidInput_ReturnsQuoteWithTrimmedAuthorAndText()
    {
        // Arrange
        var author = "  Ada Lovelace  ";
        var text = "  Some text  ";

        // Act
        var result = Quote.Create(author, text, CreatedAt);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Author.Should().Be("Ada Lovelace");
        result.Value.Text.Should().Be("Some text");
        result.Value.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_OffsetTime_StoresTheUtcInstant()
    {
        // Arrange
        var indiaTime = new DateTimeOffset(2026, 12, 9, 15, 30, 0, TimeSpan.FromHours(5.5));

        // Act
        var quote = Quote.Create("Ada", "Text", indiaTime).Value;

        // Assert
        quote.CreatedAt.Should().Be(new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc));
        quote.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Create_OwnerGiven_StoresTheOwner()
    {
        // Arrange
        var owner = "local|1";

        // Act
        var quote = Quote.Create("Ada", "Text", CreatedAt, owner).Value;

        // Assert
        quote.OwnerId.Should().Be("local|1");
    }

    [Fact]
    public void Create_NoOwner_LeavesTheOwnerNull()
    {
        // Arrange / Act
        var quote = Quote.Create("Ada", "Text", CreatedAt).Value;

        // Assert
        quote.OwnerId.Should().BeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public void Create_AuthorWithinTheLimit_Succeeds(int length)
    {
        // Arrange
        var author = new string('a', length);

        // Act
        var result = Quote.Create(author, "Text", CreatedAt);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    public void Create_TextWithinTheLimit_Succeeds(int length)
    {
        // Arrange
        var text = new string('t', length);

        // Act
        var result = Quote.Create("Ada", text, CreatedAt);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Create_TextOfMaxLengthPaddedWithSpaces_SucceedsBecauseTrimmingComesFirst()
    {
        // Arrange
        var text = "  " + new string('t', 1000) + "  ";

        // Act
        var result = Quote.Create("Ada", text, CreatedAt);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Text.Should().HaveLength(1000);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankAuthor_ReturnsInvalidAuthorError(string? author)
    {
        // Arrange / Act
        var result = Quote.Create(author, "Text", CreatedAt);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Code = DomainErrorCode.InvalidAuthor, Field = "Author" }, o => o.ExcludingMissingMembers());
    }

    [Fact]
    public void Create_AuthorLongerThan200Characters_ReturnsInvalidAuthorError()
    {
        // Arrange
        var author = new string('a', 201);

        // Act
        var result = Quote.Create(author, "Text", CreatedAt);

        // Assert
        result.Error.Code.Should().Be(DomainErrorCode.InvalidAuthor);
        result.Error.Message.Should().Contain("201");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t ")]
    public void Create_BlankText_ReturnsInvalidTextError(string? text)
    {
        // Arrange / Act
        var result = Quote.Create("Ada", text, CreatedAt);

        // Assert
        result.Error.Code.Should().Be(DomainErrorCode.InvalidText);
        result.Error.Field.Should().Be("Text");
    }

    [Fact]
    public void Create_TextLongerThan1000Characters_ReturnsInvalidTextError()
    {
        // Arrange
        var text = new string('t', 1001);

        // Act
        var result = Quote.Create("Ada", text, CreatedAt);

        // Assert
        result.Error.Code.Should().Be(DomainErrorCode.InvalidText);
        result.Error.Message.Should().Contain("1001");
    }

    [Fact]
    public void Create_BadAuthorAndBadText_ReportsBothErrorsAtOnce()
    {
        // Arrange / Act
        var result = Quote.Create(" ", new string('t', 1001), CreatedAt);

        // Assert
        result.Errors.Select(e => e.Code).Should().BeEquivalentTo(
            [DomainErrorCode.InvalidAuthor, DomainErrorCode.InvalidText]);
    }

    [Fact]
    public void Create_InvalidInput_ReadingValueThrows()
    {
        // Arrange
        var result = Quote.Create(null, null, CreatedAt);

        // Act
        var read = () => result.Value;

        // Assert
        read.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Delete_NotYetDeleted_ReturnsTrueAndMarksTheQuoteDeleted()
    {
        // Arrange
        var quote = Quote.Create("Ada", "Text", CreatedAt).Value;

        // Act
        var changed = quote.Delete();

        // Assert
        changed.Should().BeTrue();
        quote.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public void Delete_AlreadyDeleted_ReturnsFalse()
    {
        // Arrange
        var quote = Quote.Create("Ada", "Text", CreatedAt).Value;
        quote.Delete();

        // Act
        var changed = quote.Delete();

        // Assert
        changed.Should().BeFalse();
    }
}
