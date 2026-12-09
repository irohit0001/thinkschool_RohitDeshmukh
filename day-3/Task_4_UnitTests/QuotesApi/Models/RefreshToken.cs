namespace QuotesApi.Models;

/// <summary>One refresh token in a rotation chain. Only SHA-256 hashes are stored.</summary>
public class RefreshToken
{
    public int Id { get; set; }

    /// <summary>Hash of the token; the raw value is only ever sent to the client.</summary>
    public string Token { get; set; } = string.Empty;

    public int UserId { get; set; }

    /// <summary>Shared by every token descended from one login, so the chain can be revoked together.</summary>
    public Guid FamilyId { get; set; }

    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }

    /// <summary>Hash of the successor. Set only when this token was rotated.</summary>
    public string? ReplacedByToken { get; set; }
}
