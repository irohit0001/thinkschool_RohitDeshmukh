using Azure.Core;
using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Microsoft.Extensions.Configuration;
using QuotesApi.Extensions;

namespace QuotesApi.Tests.Unit.Infrastructure;

/// <summary>
/// A plain ConfigurationBuilder only collects sources; nothing is loaded (and no vault is called) until Build().
/// So these tests see what Program.cs would add without touching Azure.
/// </summary>
public class KeyVaultExtensionsTests
{
    [Fact]
    public void WithoutAVaultUri_NoKeyVaultSourceIsAdded()
    {
        // Arrange
        var current = new ConfigurationBuilder().Build();
        var builder = new ConfigurationBuilder();

        // Act
        builder.AddQuotesKeyVault(current, new UnusedCredential());

        // Assert
        builder.Sources.Should().BeEmpty("tests, CI and plain local runs read no vault");
    }

    [Fact]
    public void WithAVaultUri_AKeyVaultSourceIsAddedLast()
    {
        // Arrange
        var current = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [KeyVaultExtensions.KeyVaultUriKey] = "https://quotes-test-vault.vault.azure.net/",
            })
            .Build();
        var builder = new ConfigurationBuilder().AddInMemoryCollection();

        // Act
        builder.AddQuotesKeyVault(current, new UnusedCredential());

        // Assert: last source wins, so a vault secret overrides appsettings and environment variables.
        builder.Sources.Last().Should().BeOfType<AzureKeyVaultConfigurationSource>();
    }

    private sealed class UnusedCredential : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("no token is requested before Build()");

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("no token is requested before Build()");
    }
}
