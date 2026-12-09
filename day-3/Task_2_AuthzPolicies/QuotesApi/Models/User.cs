namespace QuotesApi.Models;

public class User
{
    public const int EmailMaxLength = 320;

    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>Space-separated scopes put into this user's tokens. Empty means read-only.</summary>
    public string Scopes { get; set; } = string.Empty;
}
