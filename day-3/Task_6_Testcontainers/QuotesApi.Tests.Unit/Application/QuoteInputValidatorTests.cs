using QuotesApi.Application;
using QuotesApi.Endpoints;

namespace QuotesApi.Tests.Unit.Application;

public class QuoteInputValidatorTests
{
    [Fact]
    public void Validate_AuthorAndTextPresent_ReturnsNoErrors()
    {
        // Arrange
        var validator = new QuoteInputValidator();
        var request = new QuoteInputRequest("Ada Lovelace", "That brain of mine is something more than merely mortal.");

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankAuthor_ReturnsOnlyAnAuthorError(string? author)
    {
        // Arrange
        var validator = new QuoteInputValidator();
        var request = new QuoteInputRequest(author, "Some text");

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().ContainKey("Author").WhoseValue.Should().ContainSingle().Which.Should().Contain("Author");
        errors.Should().NotContainKey("Text");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\t \n")]
    public void Validate_BlankText_ReturnsOnlyATextError(string? text)
    {
        // Arrange
        var validator = new QuoteInputValidator();
        var request = new QuoteInputRequest("Ada", text);

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().ContainKey("Text").WhoseValue.Should().ContainSingle().Which.Should().Contain("Text");
        errors.Should().NotContainKey("Author");
    }

    [Fact]
    public void Validate_BothBlank_ReturnsBothErrors()
    {
        // Arrange
        var validator = new QuoteInputValidator();
        var request = new QuoteInputRequest(null, " ");

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Keys.Should().BeEquivalentTo("Author", "Text");
    }

    [Fact]
    public void Validate_VeryLongAuthorAndText_ReturnsNoErrorsBecauseLengthRulesLiveInQuoteCreate()
    {
        // Arrange
        var validator = new QuoteInputValidator();
        var request = new QuoteInputRequest(new string('a', 5000), new string('t', 5000));

        // Act
        var errors = validator.Validate(request);

        // Assert
        errors.Should().BeEmpty();
    }
}
