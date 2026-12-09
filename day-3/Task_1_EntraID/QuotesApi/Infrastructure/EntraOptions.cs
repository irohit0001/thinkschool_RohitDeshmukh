namespace QuotesApi.Infrastructure;

/// <summary>Values from the Entra app registration. None of them is a secret.</summary>
public sealed class EntraOptions
{
    public const string SectionName = "Entra";

    public string? TenantId { get; set; }

    /// <summary>The "aud" of a v2.0 access token: the API app registration's client ID.</summary>
    public string? Audience { get; set; }

    public string Authority => $"https://login.microsoftonline.com/{TenantId}/v2.0";
}
