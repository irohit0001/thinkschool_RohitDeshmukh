using System.Security.Claims;

namespace QuotesApi.Authorization;

public static class OwnerKey
{
    /// <summary>
    /// Identifies a caller across both issuers as "scheme|subject", for example "local|1" or
    /// "entra|&lt;oid&gt;", so local user 1 and an Entra subject "1" are different owners. The scheme
    /// name is set by our own configuration (TokenValidationParameters.AuthenticationType), never
    /// by the token. Entra's "oid" is preferred over "sub" because "sub" differs per application.
    /// Null when the token has no subject. Short on purpose: it must fit Collection.OwnerIdMaxLength.
    /// </summary>
    public static string? GetOwnerKey(this ClaimsPrincipal user)
    {
        var subject = (user.FindFirst("oid") ?? user.FindFirst("sub"))?.Value;
        var scheme = user.Identity?.AuthenticationType;

        return string.IsNullOrEmpty(subject) || string.IsNullOrEmpty(scheme)
            ? null
            : $"{scheme}|{subject}";
    }
}
