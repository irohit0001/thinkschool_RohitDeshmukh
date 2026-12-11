using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QuotesApi.Application;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Tests.Integration;

/// <summary>Test clock: returns exactly the time the test sets.</summary>
public sealed class FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

/// <summary>
/// Boots the real app in memory. Two things are replaced, everything else (routing, auth, validation,
/// EF migrations, error handling) stays real:
///   1. the database: a private in-memory SQLite connection, so one factory = one fresh DB, gone on dispose;
///   2. IClock: a FakeClock the test controls.
/// Every test class creates its own factory, so no state is shared between tests.
/// </summary>
public sealed class QuotesApiFactory : WebApplicationFactory<Program>
{
    public const string Email = "tester@example.com";
    public const string Password = "correct horse battery staple";

    private readonly string _testKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    // An in-memory SQLite database lives only as long as its connection, so we hold it open.
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    /// <summary>
    /// The fake clock starts at the real "now" (to the second): the JWT middleware checks token lifetimes against
    /// the real wall clock, so a token stamped with a time in the future or far past would be rejected.
    /// Tests then move the clock forward from here.
    /// </summary>
    public DateTimeOffset StartTime { get; } = DateTimeOffset.UtcNow.AddTicks(-(DateTimeOffset.UtcNow.Ticks % TimeSpan.TicksPerSecond));

    public FakeClock Clock { get; }

    /// <summary>Every log event the app writes while this factory's host runs.</summary>
    public CapturedLogs Logs { get; } = new();

    /// <summary>Every span exported while this factory's host runs (see the filter note in ConfigureWebHost).</summary>
    public CapturedSpans Spans { get; } = new();

    /// <summary>Every log record that reaches the OpenTelemetry log pipeline (what App Insights would receive).</summary>
    public CapturedOtelLogs OtelLogs { get; } = new();

    /// <summary>Extra configuration for one test, applied before the app reads its settings.</summary>
    public Dictionary<string, string> Settings { get; } = new();

    public QuotesApiFactory()
    {
        Clock = new FakeClock(StartTime);
        _testKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // builder.UseSetting("Logging:LogLevel:Default", "Warning");
        // builder.UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore", "Warning");
        builder.UseSetting("Jwt:SigningKey", _testKey);
        // A developer's user-secrets may hold KeyVault:Uri. Tests must never read the real vault
        // (it would switch on App Insights with the real connection string), so blank it here.
        builder.UseSetting("KeyVault:Uri", "");
        foreach (var (key, value) in Settings) builder.UseSetting(key, value);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<QuotesDbContext>>();
            services.AddDbContext<QuotesDbContext>(o => o.UseSqlite(_connection));

            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);

            // Serilog's ReadFrom.Services picks this up, so tests can assert on real log events.
            services.AddSingleton<Serilog.Core.ILogEventSink>(Logs);

            // Every finished span goes into Spans. ActivityListeners are process-wide, so this list also
            // receives spans from other test hosts running in parallel: filter by trace id.
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans));
            services.ConfigureOpenTelemetryLoggerProvider(logging => logging.AddInMemoryExporter(OtelLogs));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }

    public async Task SeedUserAsync(string email = Email, string scopes = "quotes.write")
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        db.Users.Add(new User { Email = email, PasswordHash = BCrypt.Net.BCrypt.EnhancedHashPassword(Password), Scopes = scopes });
        await db.SaveChangesAsync();
    }

    /// <summary>A new client for this factory. Each test builds its own, so headers never leak between tests.</summary>
    public HttpClient NewClient() => CreateClient();

    public async Task<(string AccessToken, string RefreshToken)> LoginAsync(HttpClient client, string email = Email, string password = Password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (body.GetProperty("access_token").GetString()!, body.GetProperty("refresh_token").GetString()!);
    }

    /// <summary>Seeds a user, logs in through the real endpoint and returns a client carrying the bearer token.</summary>
    public async Task<HttpClient> NewAuthenticatedClientAsync(string email = Email, string scopes = "quotes.write")
    {
        await SeedUserAsync(email, scopes);
        var client = NewClient();
        var (access, _) = await LoginAsync(client, email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return client;
    }
}
