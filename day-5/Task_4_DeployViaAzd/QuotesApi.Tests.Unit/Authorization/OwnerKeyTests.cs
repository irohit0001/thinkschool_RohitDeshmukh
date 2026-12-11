using System.Security.Claims;
using QuotesApi.Authorization;

namespace QuotesApi.Tests.Unit.Authorization;

public class OwnerKeyTests
{
    [Fact]
    public void GetOwnerKey_LocalToken_ReturnsSchemeAndSubject()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));

        // Act
        var key = user.GetOwnerKey();

        // Assert
        key.Should().Be("local|1");
    }

    [Fact]
    public void GetOwnerKey_EntraTokenWithOidAndSub_PrefersOid()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "per-app-id"), new Claim("oid", "directory-id")], "entra"));

        // Act
        var key = user.GetOwnerKey();

        // Assert
        key.Should().Be("entra|directory-id");
    }

    [Fact]
    public void GetOwnerKey_SameSubjectFromDifferentSchemes_ReturnsDifferentKeys()
    {
        // Arrange
        var local = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "local"));
        var entra = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")], "entra"));

        // Act
        var localKey = local.GetOwnerKey();
        var entraKey = entra.GetOwnerKey();

        // Assert
        localKey.Should().NotBe(entraKey);
    }

    [Fact]
    public void GetOwnerKey_NoSubjectClaim_ReturnsNull()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("email", "ada@example.com")], "local"));

        // Act
        var key = user.GetOwnerKey();

        // Assert
        key.Should().BeNull();
    }

    [Fact]
    public void GetOwnerKey_EmptySubjectClaim_ReturnsNull()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "")], "local"));

        // Act
        var key = user.GetOwnerKey();

        // Assert
        key.Should().BeNull();
    }

    [Fact]
    public void GetOwnerKey_IdentityWithoutAnAuthenticationType_ReturnsNull()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")]));

        // Act
        var key = user.GetOwnerKey();

        // Assert
        key.Should().BeNull();
    }

    // No identity at all, or an identity the app did not authenticate: there is no owner to record.
    [Fact]
    public void GetOwnerKey_PrincipalWithNoIdentity_ReturnsNull() =>
        new ClaimsPrincipal().GetOwnerKey().Should().BeNull();

    [Fact]
    public void GetOwnerKey_UnauthenticatedIdentity_ReturnsNull()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "1")]));

        user.GetOwnerKey().Should().BeNull();
    }
}
