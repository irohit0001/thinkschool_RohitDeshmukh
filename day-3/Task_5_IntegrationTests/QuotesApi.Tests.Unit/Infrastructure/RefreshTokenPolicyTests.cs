using QuotesApi.Infrastructure;
using QuotesApi.Models;

namespace QuotesApi.Tests.Unit.Infrastructure;

public class RefreshTokenPolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Evaluate_TokenNotFound_Rejects()
    {
        // Arrange
        RefreshToken? stored = null;

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(RefreshTokenVerdict.Reject);
    }

    [Fact]
    public void Evaluate_ActiveUnusedToken_Rotates()
    {
        // Arrange
        var stored = new RefreshToken { ExpiresAt = Now.AddDays(7) };

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(RefreshTokenVerdict.Rotate);
    }

    [Fact]
    public void Evaluate_TokenAlreadyRotated_DetectsReuse()
    {
        // Arrange
        var stored = new RefreshToken { ExpiresAt = Now.AddDays(7), RevokedAt = Now.AddMinutes(-1), ReplacedByToken = "NEXT" };

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(RefreshTokenVerdict.ReuseDetected);
    }

    [Fact]
    public void Evaluate_RotatedTokenThatHasAlsoExpired_StillDetectsReuse()
    {
        // Arrange
        var stored = new RefreshToken { ExpiresAt = Now.AddDays(-1), RevokedAt = Now.AddDays(-8), ReplacedByToken = "NEXT" };

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(RefreshTokenVerdict.ReuseDetected);
    }

    [Fact]
    public void Evaluate_RevokedButNeverRotatedToken_Rejects()
    {
        // Arrange
        var stored = new RefreshToken { ExpiresAt = Now.AddDays(7), RevokedAt = Now.AddMinutes(-1) };

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(RefreshTokenVerdict.Reject);
    }

    [Fact]
    public void Evaluate_ExpiredToken_Rejects()
    {
        // Arrange
        var stored = new RefreshToken { ExpiresAt = Now.AddSeconds(-1) };

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(RefreshTokenVerdict.Reject);
    }

    [Fact]
    public void Evaluate_TokenExpiringAtThisExactInstant_Rejects()
    {
        // Arrange
        var stored = new RefreshToken { ExpiresAt = Now };

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(RefreshTokenVerdict.Reject);
    }

    [Fact]
    public void Evaluate_TokenExpiringOneTickFromNow_Rotates()
    {
        // Arrange
        var stored = new RefreshToken { ExpiresAt = Now.AddTicks(1) };

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(RefreshTokenVerdict.Rotate);
    }

    [Theory]
    [InlineData(-8, RefreshTokenVerdict.Reject)]
    [InlineData(0, RefreshTokenVerdict.Reject)]
    [InlineData(1, RefreshTokenVerdict.Rotate)]
    [InlineData(7, RefreshTokenVerdict.Rotate)]
    public void Evaluate_ClockMovesAcrossExpiry_FlipsFromRotateToReject(int daysUntilExpiry, RefreshTokenVerdict expected)
    {
        // Arrange
        var stored = new RefreshToken { ExpiresAt = Now.AddDays(daysUntilExpiry) };

        // Act
        var verdict = RefreshTokenPolicy.Evaluate(stored, Now);

        // Assert
        verdict.Should().Be(expected);
    }
}
