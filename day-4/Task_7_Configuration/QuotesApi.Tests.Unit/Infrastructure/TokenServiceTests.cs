using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using QuotesApi.Infrastructure;
using QuotesApi.Models;
using QuotesApi.Tests.Unit.Fakes;

namespace QuotesApi.Tests.Unit.Infrastructure;

public class TokenServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    // A made-up 32-byte key that only exists in this test file.
    private static readonly string TestKey = Convert.ToBase64String(Enumerable.Repeat((byte)7, 32).ToArray());

    private static JwtOptions Options(int accessMinutes = 15, int refreshDays = 7) => new()
    {
        Issuer = "QuotesApi",
        Audience = "QuotesApi.Clients",
        SigningKey = TestKey,
        AccessTokenLifetime = TimeSpan.FromMinutes(accessMinutes),
        RefreshTokenLifetime = TimeSpan.FromDays(refreshDays),
    };

    [Fact]
    public void Issue_FixedClock_AccessTokenLivesForTheConfiguredMinutes()
    {
        // Arrange
        var clock = new FakeClock(Now);
        var service = new TokenService(Microsoft.Extensions.Options.Options.Create(Options(accessMinutes: 15)), clock);
        var user = new User { Id = 1, Email = "ada@example.com" };

        // Act
        var issued = service.Issue(user);

        // Assert
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(issued.AccessToken);
        jwt.ValidFrom.Should().Be(Now.UtcDateTime);
        jwt.ValidTo.Should().Be(Now.UtcDateTime.AddMinutes(15));
        issued.ExpiresInSeconds.Should().Be(900);
    }

    [Fact]
    public void Issue_AnyUser_PutsIssuerAudienceSubjectAndEmailInTheToken()
    {
        // Arrange
        var service = new TokenService(Microsoft.Extensions.Options.Options.Create(Options()), new FakeClock(Now));
        var user = new User { Id = 42, Email = "ada@example.com" };

        // Act
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(service.Issue(user).AccessToken);

        // Assert
        jwt.Issuer.Should().Be("QuotesApi");
        jwt.Audiences.Should().ContainSingle().Which.Should().Be("QuotesApi.Clients");
        jwt.Subject.Should().Be("42");
        jwt.GetClaim("email").Value.Should().Be("ada@example.com");
    }

    [Fact]
    public void Issue_UserWithTwoScopes_AddsOneScopeClaimForEach()
    {
        // Arrange
        var service = new TokenService(Microsoft.Extensions.Options.Options.Create(Options()), new FakeClock(Now));
        var user = new User { Id = 1, Email = "ada@example.com", Scopes = "quotes.read quotes.write" };

        // Act
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(service.Issue(user).AccessToken);

        // Assert
        jwt.Claims.Where(c => c.Type == "scope").Select(c => c.Value)
            .Should().BeEquivalentTo("quotes.read", "quotes.write");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Issue_UserWithoutScopes_AddsNoScopeClaim(string scopes)
    {
        // Arrange
        var service = new TokenService(Microsoft.Extensions.Options.Options.Create(Options()), new FakeClock(Now));
        var user = new User { Id = 1, Email = "ada@example.com", Scopes = scopes };

        // Act
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(service.Issue(user).AccessToken);

        // Assert
        jwt.Claims.Should().NotContain(c => c.Type == "scope");
    }

    [Fact]
    public void Issue_FixedClock_RefreshTokenExpiresAfterTheConfiguredDays()
    {
        // Arrange
        var service = new TokenService(Microsoft.Extensions.Options.Options.Create(Options(refreshDays: 7)), new FakeClock(Now));

        // Act
        var issued = service.Issue(new User { Id = 1, Email = "ada@example.com" });

        // Assert
        issued.RefreshTokenExpiresAt.Should().Be(Now.UtcDateTime.AddDays(7));
    }

    [Fact]
    public void Issue_ClockMoves_NewTokenExpiryMovesWithIt()
    {
        // Arrange
        var clock = new FakeClock(Now);
        var service = new TokenService(Microsoft.Extensions.Options.Options.Create(Options(refreshDays: 7)), clock);
        var user = new User { Id = 1, Email = "ada@example.com" };
        var first = service.Issue(user);

        // Act
        clock.UtcNow = Now.AddDays(3);
        var second = service.Issue(user);

        // Assert
        (second.RefreshTokenExpiresAt - first.RefreshTokenExpiresAt).Should().Be(TimeSpan.FromDays(3));
    }

    [Fact]
    public void Issue_AnyUser_ReturnsTheHashOfTheRefreshTokenNotTheTokenItself()
    {
        // Arrange
        var service = new TokenService(Microsoft.Extensions.Options.Options.Create(Options()), new FakeClock(Now));

        // Act
        var issued = service.Issue(new User { Id = 1, Email = "ada@example.com" });

        // Assert
        issued.RefreshTokenHash.Should().Be(TokenService.HashRefreshToken(issued.RefreshToken));
        issued.RefreshTokenHash.Should().NotBe(issued.RefreshToken);
    }

    [Fact]
    public void Issue_CalledTwiceForTheSameUser_ReturnsDifferentRefreshTokens()
    {
        // Arrange
        var service = new TokenService(Microsoft.Extensions.Options.Options.Create(Options()), new FakeClock(Now));
        var user = new User { Id = 1, Email = "ada@example.com" };

        // Act
        var first = service.Issue(user);
        var second = service.Issue(user);

        // Assert
        second.RefreshToken.Should().NotBe(first.RefreshToken);
        second.AccessToken.Should().NotBe(first.AccessToken);
    }

    [Fact]
    public void HashRefreshToken_SameInput_ReturnsTheSame64CharacterHexString()
    {
        // Arrange
        var token = "abc";

        // Act
        var first = TokenService.HashRefreshToken(token);
        var second = TokenService.HashRefreshToken(token);

        // Assert
        first.Should().Be(second);
        first.Should().MatchRegex("^[0-9A-F]{64}$");
    }

    [Fact]
    public void HashRefreshToken_DifferentInputs_ReturnDifferentHashes()
    {
        // Arrange / Act
        var a = TokenService.HashRefreshToken("abc");
        var b = TokenService.HashRefreshToken("abd");

        // Assert
        a.Should().NotBe(b);
    }
}
