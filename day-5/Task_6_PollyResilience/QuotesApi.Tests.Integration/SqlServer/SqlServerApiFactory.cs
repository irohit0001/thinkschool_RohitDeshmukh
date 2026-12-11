using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Application;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Tests.Integration.SqlServer;

/// <summary>
/// The real app on a real SQL Server. Only the connection string and IClock are replaced.
/// Program applies the SQL Server migrations on startup. The database is unique to this factory and
/// dropped when it is disposed, so tests stay independent.
/// </summary>
public sealed class SqlServerApiFactory : WebApplicationFactory<Program>
{
    public const string Email = "tester@example.com";
    public const string Password = "correct horse battery staple";

    private readonly string _serverConnectionString;
    private readonly string _databaseName = $"quotes_{Guid.NewGuid():N}";
    private readonly string _jwtKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    public DateTimeOffset StartTime { get; } = DateTimeOffset.UtcNow.AddTicks(-(DateTimeOffset.UtcNow.Ticks % TimeSpan.TicksPerSecond));
    public FakeClock Clock { get; }

    public SqlServerApiFactory(SqlServerFixture server)
    {
        _serverConnectionString = server.ConnectionString;
        Clock = new FakeClock(StartTime);
    }

    private string DatabaseConnectionString =>
        new SqlConnectionStringBuilder(_serverConnectionString) { InitialCatalog = _databaseName }.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Database:Provider", "SqlServer");
        builder.UseSetting("ConnectionStrings:DefaultConnection", DatabaseConnectionString);
        builder.UseSetting("Jwt:SigningKey", _jwtKey);
        builder.UseSetting("KeyVault:Uri", ""); // never the real vault from tests
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;

        // Drop this test's database so the shared container does not fill up.
        SqlConnection.ClearAllPools();
        using var connection = new SqlConnection(_serverConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"IF DB_ID(N'{_databaseName}') IS NOT NULL BEGIN ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_databaseName}]; END";
        command.ExecuteNonQuery();
    }

    public async Task SeedUserAsync(string email = Email, string scopes = "quotes.write")
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        db.Users.Add(new User { Email = email, PasswordHash = BCrypt.Net.BCrypt.EnhancedHashPassword(Password), Scopes = scopes });
        await db.SaveChangesAsync();
    }

    public async Task<(string AccessToken, string RefreshToken)> LoginAsync(HttpClient client, string email = Email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("access_token").GetString()!, body.GetProperty("refresh_token").GetString()!);
    }

    public async Task<HttpClient> NewAuthenticatedClientAsync(string email = Email, string scopes = "quotes.write")
    {
        await SeedUserAsync(email, scopes);
        var client = CreateClient();
        var (access, _) = await LoginAsync(client, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return client;
    }
}
