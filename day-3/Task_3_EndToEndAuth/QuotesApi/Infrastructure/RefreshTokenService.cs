using Microsoft.EntityFrameworkCore;
using QuotesApi.Application;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Infrastructure;

/// <summary>Server-side, single-use, rotating refresh tokens with reuse detection.</summary>
public sealed class RefreshTokenService(
    QuotesDbContext db,
    TokenService tokens,
    IClock clock,
    ILogger<RefreshTokenService> logger)
{
    /// <summary>Login: starts a new family.</summary>
    public async Task<IssuedTokens> StartAsync(User user, CancellationToken ct)
    {
        var issued = tokens.Issue(user);
        db.RefreshTokens.Add(NewRow(issued, user.Id, Guid.NewGuid()));
        await db.SaveChangesAsync(ct);
        return issued;
    }

    /// <summary>Returns a new pair, or null when the caller has to sign in again.</summary>
    public async Task<IssuedTokens?> RotateAsync(string refreshToken, CancellationToken ct)
    {
        var hash = TokenService.HashRefreshToken(refreshToken);

        // The transaction takes SQLite's write lock before reading, so two requests presenting
        // the same token are handled one after the other.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var current = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.Token == hash, ct);
        if (current is null)
        {
            return null;
        }

        var now = clock.UtcNow.UtcDateTime;

        if (current.ReplacedByToken is not null)
        {
            // Already rotated and presented again: someone else holds a copy.
            await RevokeFamilyAsync(current, now);
            await transaction.CommitAsync(CancellationToken.None);
            return null;
        }

        if (current.RevokedAt is not null || current.ExpiresAt <= now)
        {
            return null;
        }

        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == current.UserId, ct);
        var issued = tokens.Issue(user);

        // Conditional update: even without the lock, only one request can revoke an active token.
        var claimed = await db.RefreshTokens
            .Where(t => t.Id == current.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedByToken, issued.RefreshTokenHash), ct);
        if (claimed == 0)
        {
            return null;
        }

        db.RefreshTokens.Add(NewRow(issued, user.Id, current.FamilyId));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return issued;
    }

    /// <summary>Logout: revokes this token. Unknown or already revoked tokens are ignored.</summary>
    public async Task RevokeAsync(string refreshToken, CancellationToken ct)
    {
        var hash = TokenService.HashRefreshToken(refreshToken);
        var now = clock.UtcNow.UtcDateTime;

        await db.RefreshTokens
            .Where(t => t.Token == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), ct);
    }

    // No CancellationToken on purpose: a disconnecting caller must not stop the revocation.
    private async Task RevokeFamilyAsync(RefreshToken reused, DateTime now)
    {
        var revoked = await db.RefreshTokens
            .Where(t => t.FamilyId == reused.FamilyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), CancellationToken.None);

        logger.LogWarning(
            "SECURITY: refresh token reuse detected for user {UserId}, family {FamilyId}. Revoked {Count} active token(s).",
            reused.UserId, reused.FamilyId, revoked);
    }

    private static RefreshToken NewRow(IssuedTokens issued, int userId, Guid familyId) => new()
    {
        Token = issued.RefreshTokenHash,
        UserId = userId,
        FamilyId = familyId,
        ExpiresAt = issued.RefreshTokenExpiresAt,
    };
}
