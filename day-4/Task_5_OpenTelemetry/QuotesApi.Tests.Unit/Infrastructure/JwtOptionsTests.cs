using QuotesApi.Infrastructure;

namespace QuotesApi.Tests.Unit.Infrastructure;

/// <summary>
/// The signing key is the one secret that protects every token. These tests pin that a bad key is
/// refused with a clear message, because the app validates it at startup instead of failing on the first login.
/// </summary>
public class JwtOptionsTests
{
    [Fact]
    public void GetKeyBytes_WithAValidBase64Key_ReturnsTheDecodedBytes()
    {
        var key = new byte[32];
        Random.Shared.NextBytes(key);
        var options = new JwtOptions { SigningKey = Convert.ToBase64String(key) };

        options.GetKeyBytes().Should().Equal(key);
    }

    [Fact]
    public void GetKeyBytes_WhenTheKeyIsNotBase64_ThrowsWithAHowToFixMessage()
    {
        var options = new JwtOptions { SigningKey = "this is not base64!" };

        var act = () => options.GetKeyBytes();

        act.Should().Throw<InvalidOperationException>().WithMessage("*Base64*");
    }

    [Fact]
    public void GetKeyBytes_WhenTheKeyIsShorterThan256Bits_Throws()
    {
        var options = new JwtOptions { SigningKey = Convert.ToBase64String(new byte[16]) };

        var act = () => options.GetKeyBytes();

        act.Should().Throw<InvalidOperationException>().WithMessage("*at least*");
    }
}
