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

        services.AddDbContext<QuotesDbContext>(options =>
            options.UseSqlite(connectionString));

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
