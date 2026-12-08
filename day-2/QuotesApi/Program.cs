using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Endpoints;
using QuotesApi.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();

using (var scope = app.Services.CreateScope())
{
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();

    logger.LogInformation("Applying EF Core SQLite migrations on startup");
    await db.Database.MigrateAsync();
}

app.MapQuoteEndpoints();
app.MapCollectionEndpoints();

app.Run();

