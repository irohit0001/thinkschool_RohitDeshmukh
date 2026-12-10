using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Application;
using QuotesApi.Models;

namespace QuotesApi.Infrastructure;

public sealed record IssuedTokens(string AccessToken, string RefreshToken, int ExpiresInSeconds, string RefreshTokenHash, DateTime RefreshTokenExpiresAt);

/// <summary>
/// A singleton, so it takes IOptions (read once) on purpose, not IOptionsMonitor: the JwtBearer handler that
/// validates these tokens also reads the key and issuer once at startup. If this service picked up a new key
/// while the validator kept the old one, every token it issued would be rejected. Changing Jwt settings needs
/// a restart, by design.
/// </summary>
public sealed class TokenService(IOptions<JwtOptions> options, IClock clock)
{
    private readonly JwtOptions _options = options.Value;
    private readonly SymmetricSecurityKey _key = new(options.Value.GetKeyBytes());

    public IssuedTokens Issue(User user)
    {
        var now = clock.UtcNow.UtcDateTime;
        var lifetime = _options.AccessTokenLifetime;

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + lifetime,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
                .. user.Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => new Claim(Authorization.Scopes.ClaimType, s)),
            ]),
            SigningCredentials = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256),
        };
        var accessToken = new JsonWebTokenHandler().CreateToken(descriptor);

        var refresh = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        return new IssuedTokens(
            accessToken, refresh, (int)lifetime.TotalSeconds,
            HashRefreshToken(refresh), now + _options.RefreshTokenLifetime);
    }

    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
