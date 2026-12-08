using Microsoft.EntityFrameworkCore;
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
}

app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

app.Run();

// Lets the integration tests host the real app with WebApplicationFactory<Program>.
public partial class Program;
