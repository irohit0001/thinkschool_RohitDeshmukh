using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Authorization;
using QuotesApi.Data;
using QuotesApi.Endpoints;
using QuotesApi.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Fail fast on lifetime mistakes in Development: ValidateScopes rejects a singleton that
// captures a scoped service; ValidateOnBuild checks every registration can be constructed.
builder.Host.UseDefaultServiceProvider((context, options) =>
{
    var isDevelopment = context.HostingEnvironment.IsDevelopment();
    options.ValidateScopes = isDevelopment;
    options.ValidateOnBuild = isDevelopment;
});

builder.Services.AddInfrastructure(builder.Configuration);

// Two token issuers: this API (internal callers) and Entra ID (SPA users). A policy scheme reads
// the token's issuer and forwards to the matching JwtBearer handler. See AuthenticationExtensions.
builder.Services.AddQuotesAuthentication(builder.Configuration);

// Authentication says who the caller is; these policies say what they may do.
builder.Services.AddAuthorization(options =>
{
    // Claim-based: the token must carry the quotes.write scope, whichever issuer signed it.
    options.AddPolicy(Policies.CanEditQuotes, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(Scopes.ClaimType, Scopes.QuotesWrite));

    // Custom requirement: depends on stored data, so QuoteOwnerHandler decides it.
    options.AddPolicy(Policies.CanDeleteOwnQuote, policy => policy
        .RequireAuthenticatedUser()
        .AddRequirements(new QuoteOwnerRequirement()));

    options.AddPolicy(Policies.CanModifyOwnCollection, policy => policy
        .RequireAuthenticatedUser()
        .AddRequirements(new CollectionOwnerRequirement()));
});
builder.Services.AddScoped<IAuthorizationHandler, QuoteOwnerHandler>();
builder.Services.AddScoped<IAuthorizationHandler, CollectionOwnerHandler>();

var app = builder.Build();

// Besides calling DomainExceptionHandler, this middleware handles cancelled requests: when an
// OperationCanceledException escapes and HttpContext.RequestAborted is cancelled, it logs the request
// as aborted (not as an unhandled error) and sets 499 Client Closed Request. No custom code needed for that.
app.UseExceptionHandler();

using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

    logger.LogInformation("Applying EF Core SQLite migrations on startup");
    // Ctrl+C during a slow migration should stop it, not wait for it to finish.
    await db.Database.MigrateAsync(app.Lifetime.ApplicationStopping);

    // Dev convenience: no register endpoint exists, so seed one user from configuration
    // (user-secrets Seed:Email / Seed:Password). Nothing is hardcoded.
    var seedEmail = app.Configuration["Seed:Email"]?.Trim().ToLowerInvariant();
    var seedPassword = app.Configuration["Seed:Password"];
    if (app.Environment.IsDevelopment() && !string.IsNullOrEmpty(seedEmail) && !string.IsNullOrEmpty(seedPassword)
        && !await db.Users.AnyAsync(u => u.Email == seedEmail, app.Lifetime.ApplicationStopping))
    {
        db.Users.Add(new QuotesApi.Models.User
        {
            Email = seedEmail,
            PasswordHash = BCrypt.Net.BCrypt.EnhancedHashPassword(seedPassword),
            Scopes = Scopes.QuotesWrite,
        });
        await db.SaveChangesAsync(app.Lifetime.ApplicationStopping);
        logger.LogInformation("Seeded development user");
    }
}

app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

app.Run();

// Lets the integration tests host the real app with WebApplicationFactory<Program>.
public partial class Program;
