using System.Security.Claims;

namespace QuotesApi.Authorization;

public static class OwnerKey
{
    /// <summary>
    /// Identifies a caller across both issuers as "issuer|subject", so local user 1 and an Entra
    /// subject "1" are different owners. Entra's "oid" is preferred over "sub" because "sub"
    /// differs per application. Null when the token has no issuer or subject.
    /// </summary>
    public static string? GetOwnerKey(this ClaimsPrincipal user)
    {
        var subjectClaim = user.FindFirst("oid") ?? user.FindFirst("sub");
        var issuer = user.FindFirst("iss")?.Value;

        return subjectClaim is null || string.IsNullOrEmpty(subjectClaim.Value) || string.IsNullOrEmpty(issuer)
            ? null
            : $"{issuer}|{subjectClaim.Value}";
    }
}
