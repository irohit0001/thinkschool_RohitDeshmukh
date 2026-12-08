using QuotesApi.Application;
using QuotesApi.Endpoints;

namespace QuotesApi.Tests;

public class QuoteInputValidatorTests
{
    private readonly QuoteInputValidator _validator = new();

    [Fact]
    public void Validate_ValidRequest_ReturnsNoErrors()
    {
        var errors = _validator.Validate(new QuoteInputRequest("Ada", "Some text"));

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankAuthorAndText_ReturnsOriginalErrorMessages(string? blank)
    {
        var errors = _validator.Validate(new QuoteInputRequest(blank, blank));

        Assert.Equal(["Author is required and cannot be blank."], errors["Author"]);
        Assert.Equal(["Text is required and cannot be blank."], errors["Text"]);
    }
}
