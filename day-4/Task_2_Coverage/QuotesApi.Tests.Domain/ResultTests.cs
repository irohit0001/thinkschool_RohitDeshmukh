using FluentAssertions;
using QuotesApi.Domain;

namespace QuotesApi.Tests.Domain;

public class ResultTests
{
    private static readonly DomainError SomeError = new(DomainErrorCode.InvalidText, "bad", "Text");

    [Fact]
    public void Success_ExposesValue_AndNoErrors()
    {
        Result<string> result = "ok";

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("ok");
        result.Errors.Should().BeEmpty();
        result.TryGetValue(out var value).Should().BeTrue();
        value.Should().Be("ok");
    }

    [Fact]
    public void Success_ErrorAccessThrows()
    {
        Result<string> result = "ok";

        var act = () => result.Error;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Failure_ExposesErrors_AndValueAccessThrows()
    {
        Result<string> result = SomeError;

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(SomeError);
        result.TryGetValue(out _).Should().BeFalse();
        var act = () => result.Value;
        act.Should().Throw<InvalidOperationException>().WithMessage("*InvalidText*");
    }

    [Fact]
    public void Failure_WithNoErrors_IsRejected()
    {
        var act = () => Result<string>.Failure([]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Success_WithNull_IsRejected()
    {
        var act = () => Result<string>.Success(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Match_RunsTheMatchingBranch()
    {
        Result<int> ok = 2;
        Result<int> bad = SomeError;

        ok.Match(v => v * 10, _ => -1).Should().Be(20);
        bad.Match(v => v * 10, errors => errors.Count).Should().Be(1);
    }

    [Fact]
    public void GetValueOrThrow_OnFailure_ThrowsDomainExceptionWithCode()
    {
        Result<int> bad = SomeError;

        var act = () => bad.GetValueOrThrow();

        act.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCode.InvalidText);
    }

    [Fact]
    public void GetValueOrThrow_OnSuccess_ReturnsTheValue()
    {
        Result<int> ok = 42;

        ok.GetValueOrThrow().Should().Be(42);
    }
}
