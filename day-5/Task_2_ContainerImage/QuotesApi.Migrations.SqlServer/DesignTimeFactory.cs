using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using QuotesApi.Data;

namespace QuotesApi.Migrations.SqlServer;

/// <summary>
/// Only used by `dotnet ef` to generate SQL Server migrations. Generating a migration never connects to the
/// database, so the connection string below is a placeholder, not a real server or secret.
/// </summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<QuotesDbContext>
{
    public QuotesDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<QuotesDbContext>()
            .UseSqlServer("Server=.;Database=QuotesDesignTime;Trusted_Connection=True;",
                sql => sql.MigrationsAssembly(typeof(DesignTimeFactory).Assembly.GetName().Name))
            .Options;
        return new QuotesDbContext(options);
    }
}
