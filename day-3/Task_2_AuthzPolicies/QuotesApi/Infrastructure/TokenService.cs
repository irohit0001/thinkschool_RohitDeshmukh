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

public sealed class TokenService(IOptions<JwtOptions> options, IClock clock)
{
    private readonly JwtOptions _options = options.Value;
    private readonly SymmetricSecurityKey _key = new(options.Value.GetKeyBytes());

    public IssuedTokens Issue(User user)
    {
        var now = clock.UtcNow.UtcDateTime;
        var lifetime = TimeSpan.FromMinutes(_options.AccessTokenMinutes);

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
            HashRefreshToken(refresh), now.AddDays(_options.RefreshTokenDays));
    }

    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
