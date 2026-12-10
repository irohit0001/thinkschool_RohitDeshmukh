using FluentAssertions;
using QuotesApi.Domain;

namespace QuotesApi.Tests.Domain;

/// <summary>The 400 response text for a bad quote is built from DomainError.ToString, so the format is part of the API.</summary>
public class DomainErrorTests
{
    [Fact]
    public void ToString_WithAField_NamesTheField()
    {
        var error = new DomainError(DomainErrorCode.InvalidName, "Name is required.", "name");

        error.ToString().Should().Be("InvalidName (name): Name is required.");
    }

    [Fact]
    public void ToString_WithoutAField_OmitsTheParentheses()
    {
        var error = new DomainError(DomainErrorCode.InvalidName, "Name is required.");

        error.ToString().Should().Be("InvalidName: Name is required.");
    }
}
