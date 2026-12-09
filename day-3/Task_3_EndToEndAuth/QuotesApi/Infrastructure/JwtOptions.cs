using System.ComponentModel.DataAnnotations;

namespace QuotesApi.Infrastructure;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinKeyBytes = 32; // 256-bit

    [Required] public string Issuer { get; set; } = string.Empty;
    [Required] public string Audience { get; set; } = string.Empty;

    /// <summary>Base64-encoded HS256 key (at least 32 bytes). Comes from user-secrets / env, never from source.</summary>
    [Required] public string SigningKey { get; set; } = string.Empty;

    [Range(1, 1440)] public int AccessTokenMinutes { get; set; } = 15;
    [Range(1, 365)] public int RefreshTokenDays { get; set; } = 7;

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
