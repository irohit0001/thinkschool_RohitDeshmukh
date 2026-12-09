namespace QuotesApi.Models;

public class User
{
    public const int EmailMaxLength = 320;

    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;

    // SHA-256 of the opaque refresh token; the raw token is never stored.
    public string? RefreshTokenHash { get; set; }
    public DateTime? RefreshTokenExpiresAt { get; set; }
}
