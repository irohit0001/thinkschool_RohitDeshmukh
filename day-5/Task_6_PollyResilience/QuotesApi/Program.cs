using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Authorization;
using QuotesApi.Data;
using QuotesApi.Endpoints;
using QuotesApi.Extensions;
using QuotesApi.Infrastructure;
using Serilog;
using Serilog.Formatting.Compact;

var builder = WebApplication.CreateBuilder(args);

// Secrets (the App Insights connection string among them) come from Azure Key Vault when KeyVault:Uri is set.
// Nothing secret lives in appsettings or in code. See KeyVaultExtensions.
builder.Configuration.AddQuotesKeyVault(builder.Configuration);

// Fail fast on lifetime mistakes in Development: ValidateScopes rejects a singleton that
// captures a scoped service; ValidateOnBuild checks every registration can be constructed.
builder.Host.UseDefaultServiceProvider((context, options) =>
{
    var isDevelopment = context.HostingEnvironment.IsDevelopment();
    options.ValidateScopes = isDevelopment;
    options.ValidateOnBuild = isDevelopment;
});

// Serilog replaces the default logger. Levels per category come from the "Serilog" section of appsettings.
// Console format: readable text with the TraceId in Development, one JSON object per line elsewhere (what a log
// store indexes). ReadFrom.Services picks up sinks registered in DI (the integration tests add one).
// preserveStaticLogger: the static Log.Logger is never used here, and several test hosts run side by side.
// writeToProviders: every event is also handed to the Microsoft ILoggerProviders in DI. That is how logs reach
// OpenTelemetry (and from there App Insights): once Serilog owns logging, those providers get nothing otherwise.
builder.Services.AddSerilog(
    (services, logger) =>
    {
        logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext();

        if (builder.Environment.IsDevelopment())
        {
            logger.WriteTo.Console(outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] {TraceId} {SourceContext}: {Message:lj}{NewLine}{Exception}");
        }
        else
        {
            logger.WriteTo.Console(new CompactJsonFormatter());
        }
    },
    preserveStaticLogger: true,
    writeToProviders: true);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<QuotesDbContext>();

// OpenTelemetry traces, metrics and logs. Exported to App Insights when AzureMonitor:ConnectionString is set,
// over OTLP when OTEL_EXPORTER_OTLP_ENDPOINT is set, nowhere otherwise. See ObservabilityExtensions.
builder.Services.AddQuotesObservability(builder.Configuration);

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

// First in the pipeline, so every later log line (exceptions included) carries the request's TraceId.
app.UseMiddleware<CorrelationIdMiddleware>();
// One summary line per request: "HTTP POST /api/quotes responded 201 in 12.3 ms". Replaces the chatty
// Microsoft.AspNetCore request logs, which are set to Warning. It must be given the DI logger: by default it
// writes to the static Log.Logger, which preserveStaticLogger leaves silent.
app.UseSerilogRequestLogging(options => options.Logger = app.Services.GetRequiredService<Serilog.ILogger>());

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

// Liveness + readiness in one: 200 "Healthy" only when the app is up AND can query its database.
// Anonymous on purpose, so a container platform's probe can call it.
app.MapHealthChecks("/health");

app.Run();

// Lets the integration tests host the real app with WebApplicationFactory<Program>.
public partial class Program;
