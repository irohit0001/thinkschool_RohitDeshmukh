using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Infrastructure;

/// <summary>
/// The "Jwt" configuration section, bound once at startup and validated before the app takes traffic
/// (see AuthenticationExtensions). A record with init-only properties: once bound, nobody can change it.
///
/// Where each value comes from (later wins): appsettings.json -> appsettings.{Environment}.json ->
/// user-secrets (Development only) -> environment variables (Jwt__AccessTokenLifetime=00:05:00) -> Key Vault.
/// </summary>
public sealed record JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinKeyBytes = 32; // 256-bit

    [Required] public string Issuer { get; init; } = string.Empty;
    [Required] public string Audience { get; init; } = string.Empty;

    /// <summary>Base64-encoded HS256 key (at least 32 bytes). Comes from user-secrets / env / Key Vault, never from source.</summary>
    [Required] public string SigningKey { get; init; } = string.Empty;

    /// <summary>How long an access token is valid. Configured as a TimeSpan string, e.g. "00:15:00".</summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>How long a refresh token is valid, e.g. "7.00:00:00" (7 days).</summary>
    [Range(typeof(TimeSpan), "01:00:00", "365.00:00:00")]
    public TimeSpan RefreshTokenLifetime { get; init; } = TimeSpan.FromDays(7);

    public byte[] GetKeyBytes()
    {
        byte[] bytes;
        try { bytes = Convert.FromBase64String(SigningKey); }
        catch (FormatException) { throw new InvalidOperationException("Jwt:SigningKey must be Base64 (e.g. `openssl rand -base64 32`)."); }
        if (bytes.Length < MinKeyBytes)
            throw new InvalidOperationException($"Jwt:SigningKey must decode to at least {MinKeyBytes} bytes (256 bits).");
        return bytes;
    }
}
