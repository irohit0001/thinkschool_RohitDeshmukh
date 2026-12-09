using QuotesApi.Models;

namespace QuotesApi.Infrastructure;

public enum RefreshTokenVerdict
{
    /// <summary>Single-use token that is still good: swap it for a new pair.</summary>
    Rotate,

    /// <summary>Unknown, revoked or expired: the caller has to sign in again.</summary>
    Reject,

    /// <summary>Already rotated, yet presented again: someone else holds a copy, so the whole family must die.</summary>
    ReuseDetected,
}

/// <summary>
/// The decision rules for a presented refresh token, with no database and no clock of its own,
/// so every branch can be tested in microseconds. RefreshTokenService does the I/O around it.
/// </summary>
public static class RefreshTokenPolicy
{
    public static RefreshTokenVerdict Evaluate(RefreshToken? stored, DateTime nowUtc)
    {
        if (stored is null)
        {
            return RefreshTokenVerdict.Reject;
        }

        // Checked before revoked/expired on purpose: replaying a rotated token is an attack signal
        // even if that token has since expired or been revoked along with its family.
        if (stored.ReplacedByToken is not null)
        {
            return RefreshTokenVerdict.ReuseDetected;
        }

        if (stored.RevokedAt is not null || stored.ExpiresAt <= nowUtc)
        {
            return RefreshTokenVerdict.Reject;
        }

        return RefreshTokenVerdict.Rotate;
    }
}
