using Azure.Core;
using Azure.Identity;

namespace QuotesApi.Extensions;

public static class KeyVaultExtensions
{
    public const string KeyVaultUriKey = "KeyVault:Uri";

    /// <summary>
    /// Adds Azure Key Vault as a configuration source when KeyVault:Uri is set in <paramref name="current"/>
    /// (App Service setting KeyVault__Uri, or user-secrets locally). Each secret becomes a configuration key,
    /// "--" read as ":", so the secret "AzureMonitor--ConnectionString" is read as AzureMonitor:ConnectionString.
    /// Added last, so a vault value wins over appsettings and environment variables.
    ///
    /// The app holds no secret to reach the vault: DefaultAzureCredential uses the App Service managed identity
    /// in Azure and your `az login` session on a laptop. Not set (tests, CI): nothing is added, nothing is called.
    /// </summary>
    public static IConfigurationBuilder AddQuotesKeyVault(
        this IConfigurationBuilder builder, IConfiguration current, TokenCredential? credential = null)
    {
        var vaultUri = current[KeyVaultUriKey];
        if (string.IsNullOrWhiteSpace(vaultUri))
        {
            return builder;
        }

        return builder.AddAzureKeyVault(new Uri(vaultUri), credential ?? new DefaultAzureCredential());
    }
}
