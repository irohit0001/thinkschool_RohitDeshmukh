using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Extensions;

namespace QuotesApi.Tests.Auth;

/// <summary>
/// A half-configured or malformed Entra setting must stop the app at startup. If it did not,
/// the API would run with a login path that silently never matches a real token.
/// </summary>
public sealed class EntraStartupValidationTests
{
    private const string AGuid = "11111111-1111-1111-1111-111111111111";

    [Theory]
    [InlineData(AGuid, null)]
    [InlineData(null, "api://quotes")]
    public void OnlyOneOfTenantAndAudience_StopsTheApp(string? tenantId, string? audience)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => StartWith(tenantId, audience));

        Assert.Contains("both", ex.Message);
        Assert.Contains("neither", ex.Message);
    }

    [Theory]
    [InlineData("common")]
    [InlineData("organizations")]
    public void TenantThatIsNotAGuid_StopsTheApp(string tenantId)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => StartWith(tenantId, "api://quotes"));

        Assert.Contains("GUID", ex.Message);
    }

    private static void StartWith(string? tenantId, string? audience)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseTestJwt();
            // Always set both, "" meaning "not configured". Without this, a developer's user-secrets
            // (which load in Development) would fill in the missing half and hide the error.
            builder.UseSetting("Entra:TenantId", tenantId ?? "");
            builder.UseSetting("Entra:Audience", audience ?? "");
        });

        _ = factory.Server; // building the host runs service registration, which validates the settings
    }

    // No Entra section at all is the normal "local tokens only" setup, not an error.
    [Fact]
    public async Task WithoutAnEntraSection_OnlyTheLocalSchemeIsRegistered()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "i", ["Jwt:Audience"] = "a", ["Jwt:SigningKey"] = AuthTestSupport.SigningKey,
        }).Build();
        var services = new ServiceCollection().AddLogging().AddQuotesAuthentication(config);

        await using var provider = services.BuildServiceProvider();
        var schemes = (await provider.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync())
            .Select(s => s.Name).ToList();

        Assert.Contains(AuthSchemes.Local, schemes);
        Assert.DoesNotContain(AuthSchemes.Entra, schemes);
    }
}
