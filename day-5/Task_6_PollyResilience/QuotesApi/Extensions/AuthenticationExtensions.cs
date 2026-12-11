using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Authorization;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class AuthSchemes
{
    /// <summary>Default scheme. Validates nothing itself, only picks one of the two below.</summary>
    public const string Selector = "Selector";

    /// <summary>Tokens this API issues itself (internal callers).</summary>
    public const string Local = JwtBearerDefaults.AuthenticationScheme;

    /// <summary>Tokens issued by Microsoft Entra ID (SPA users).</summary>
    public const string Entra = "Entra";
}

public static class AuthenticationExtensions
{
    public static IServiceCollection AddQuotesAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => { o.GetKeyBytes(); return true; })
            .ValidateOnStart();
        services.AddSingleton<TokenService>();
        services.AddScoped<RefreshTokenService>();

        var entra = configuration.GetSection(EntraOptions.SectionName).Get<EntraOptions>() ?? new EntraOptions();
        var hasTenant = !string.IsNullOrWhiteSpace(entra.TenantId);
        var hasAudience = !string.IsNullOrWhiteSpace(entra.Audience);

        // Neither set: run with local JWT only. Half set is a mistake, so stop at startup.
        if (hasTenant != hasAudience)
        {
            throw new InvalidOperationException("Set both Entra:TenantId and Entra:Audience, or neither.");
        }

        // The tenant must be one specific directory: "common" or "organizations" would not match
        // the issuer inside a real token.
        if (hasTenant && !Guid.TryParse(entra.TenantId, out _))
        {
            throw new InvalidOperationException("Entra:TenantId must be the directory (tenant) ID, a GUID.");
        }

        var authentication = services.AddAuthentication(AuthSchemes.Selector)
            .AddPolicyScheme(AuthSchemes.Selector, "Local or Entra, by issuer", options =>
                options.ForwardDefaultSelector = context =>
                    hasTenant && IsFromTenant(context.Request, entra.TenantId!) ? AuthSchemes.Entra : AuthSchemes.Local)
            .AddJwtBearer(AuthSchemes.Local);

        services.AddOptions<JwtBearerOptions>(AuthSchemes.Local)
            .Configure<IOptions<JwtOptions>>((bearer, jwt) =>
            {
                var o = jwt.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    AuthenticationType = AuthSchemes.Local.ToLowerInvariant(),
                    ValidateIssuer = true,
                    ValidIssuer = o.Issuer,
                    ValidateAudience = true,
                    ValidAudience = o.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(o.GetKeyBytes()),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        if (hasTenant)
        {
            authentication.AddJwtBearer(AuthSchemes.Entra, bearer =>
            {
                // Signing keys are downloaded from the authority's metadata, so there is no secret here.
                bearer.Authority = entra.Authority;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    AuthenticationType = AuthSchemes.Entra.ToLowerInvariant(),
                    ValidateIssuer = true,
                    ValidIssuer = entra.Authority,
                    ValidateAudience = true,
                    ValidAudience = entra.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
                bearer.Events = new JwtBearerEvents
                {
                    // An ID token can carry the same audience. Only access tokens have scp or roles.
                    OnTokenValidated = context =>
                    {
                        if (context.Principal?.HasClaim(c => c.Type is "scp" or "roles") != true)
                        {
                            context.Fail("The token has no scp or roles claim, so it is not an access token for this API.");
                            return Task.CompletedTask;
                        }

                        AddScopeClaims(context.Principal);

                        return Task.CompletedTask;
                    },
                };
            });

            // Metadata + signing-key downloads go through the resilient "entra-metadata" client
            // (retry, circuit breaker, timeouts) instead of the bare HttpClient JwtBearer would create.
            services.AddEntraMetadataClient();
            services.AddOptions<JwtBearerOptions>(AuthSchemes.Entra)
                .Configure<IHttpClientFactory>((bearer, factory) =>
                    bearer.Backchannel = factory.CreateClient(ResilienceExtensions.EntraMetadataClient));
        }

        return services;
    }

    /// <summary>
    /// Entra puts delegated scopes in one space-separated "scp" claim and app permissions in "roles".
    /// Copy both into one "scope" claim each, so policies do not care which issuer was used.
    /// </summary>
    private static void AddScopeClaims(ClaimsPrincipal principal)
    {
        var scopes = principal.FindAll("scp")
            .SelectMany(c => c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Concat(principal.FindAll("roles").Select(c => c.Value))
            .ToList();

        ((ClaimsIdentity)principal.Identity!).AddClaims(scopes.Select(s => new Claim(Scopes.ClaimType, s)));
    }

    /// <summary>
    /// Reads the issuer WITHOUT validating the token. This only routes the request; the chosen
    /// scheme still checks signature, issuer, audience and lifetime.
    /// </summary>
    private static bool IsFromTenant(HttpRequest request, string tenantId)
    {
        const string prefix = "Bearer ";
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = header[prefix.Length..].Trim();
        var handler = new JsonWebTokenHandler();
        if (!handler.CanReadToken(token))
        {
            return false;
        }

        string issuer;
        try
        {
            issuer = handler.ReadJsonWebToken(token).Issuer;
        }
        catch (ArgumentException)
        {
            return false; // Looks like a JWT but cannot be decoded: let the local scheme reject it.
        }

        // sts.windows.net is the v1.0 issuer. It goes to the Entra scheme too, which rejects it with
        // an "issuer is invalid" error instead of a confusing signature error from the local scheme.
        return issuer.StartsWith($"https://login.microsoftonline.com/{tenantId}/", StringComparison.OrdinalIgnoreCase)
            || issuer.StartsWith($"https://sts.windows.net/{tenantId}/", StringComparison.OrdinalIgnoreCase);
    }
}
