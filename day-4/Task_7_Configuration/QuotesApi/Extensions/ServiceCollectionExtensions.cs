using Microsoft.EntityFrameworkCore;
using QuotesApi.Application;
using QuotesApi.Data;
using QuotesApi.Infrastructure;
using QuotesApi.Repositories;

namespace QuotesApi.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Data Source=quotes.db";

        // Database:Provider picks the engine. SQLite stays the default so local dev needs nothing installed;
        // CI runs the integration tests against a real SQL Server container (see QuotesApi.Tests.Integration).
        var provider = configuration["Database:Provider"] ?? DatabaseProviders.Sqlite;
        services.AddDbContext<QuotesDbContext>(options =>
        {
            switch (provider)
            {
                case DatabaseProviders.Sqlite:
                    options.UseSqlite(connectionString);
                    break;
                case DatabaseProviders.SqlServer:
                    // SQL Server has its own migrations, kept in a separate assembly so the two sets never mix.
                    options.UseSqlServer(connectionString, sql =>
                        sql.MigrationsAssembly(DatabaseProviders.SqlServerMigrationsAssembly));
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Unknown Database:Provider '{provider}'. Use '{DatabaseProviders.Sqlite}' or '{DatabaseProviders.SqlServer}'.");
            }
        });

        // Paging limits for GET /api/quotes. Validated at startup (ValidateOnStart) and again whenever a new
        // value is read, which with IOptionsSnapshot means on the first request after appsettings.json changes.
        services.AddOptions<PagingOptions>()
            .Bind(configuration.GetSection(PagingOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(o => o.DefaultPageSize <= o.MaxPageSize,
                "Paging:DefaultPageSize must not be larger than Paging:MaxPageSize.")
            .ValidateOnStart();

        // Scoped: one instance per HTTP request, sharing that request's DbContext.
        services.AddScoped<IQuoteRepository, QuoteRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddScoped<QuoteDeletionService>();
        services.AddScoped<QuoteCreationService>();
        services.AddScoped<CollectionService>();

        // Transient: stateless and cheap, a new instance every time it is resolved.
        services.AddTransient<QuoteInputValidator>();

        // Singleton: stateless and thread-safe, one instance for the app's lifetime.
        services.AddSingleton<IClock, SystemClock>();

        services.AddExceptionHandler<DomainExceptionHandler>();
        services.AddProblemDetails();

        return services;
    }
}
