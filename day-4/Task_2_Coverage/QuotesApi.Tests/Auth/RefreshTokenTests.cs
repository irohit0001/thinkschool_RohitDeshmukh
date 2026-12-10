using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuotesApi.Application;
using QuotesApi.Data;
using QuotesApi.Endpoints;
using QuotesApi.Models;

namespace QuotesApi.Tests.Auth;

public sealed class RefreshTokenTests : IAsyncLifetime
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"quotes-refresh-{Guid.NewGuid():N}.db");
    private readonly Fakes.FakeClock _clock = new() { UtcNow = DateTimeOffset.UtcNow };
    private readonly LogSink _logs = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseTestJwt()
             .UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_dbPath}")
             .ConfigureServices(s =>
             {
                 s.AddSingleton<IClock>(_clock);
                 s.AddSingleton<ILoggerProvider>(_logs);
             }));
        _client = _factory.CreateClient();
        await _factory.SeedUserAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    [Fact]
    public async Task ReusingAReplacedToken_KillsTheWholeChain_AndLogsASecurityEvent()
    {
        var first = await LoginAsync();
        var otherSession = await LoginAsync();
        var second = await RotateAsync(first);
        var third = await RotateAsync(second);

        var reuse = await RefreshAsync(first);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(third)).StatusCode); // newest token is dead too
        await RotateAsync(otherSession); // a separate login is a separate family
        Assert.Contains(_logs.Messages, m => m.StartsWith("SECURITY: refresh token reuse detected"));
        Assert.DoesNotContain(_logs.Messages, m => m.Contains(first) || m.Contains(third));
    }

    [Fact]
    public async Task Refresh_ReturnsANewPair_AndMarksTheOldTokenReplaced()
    {
        var first = await LoginAsync();

        var second = await RotateAsync(first);

        Assert.NotEqual(first, second);
        var rows = await RowsAsync();
        Assert.Equal(2, rows.Count);
        Assert.DoesNotContain(rows, r => r.Token == first || r.Token == second); // hashes only
        Assert.NotNull(rows[0].RevokedAt);
        Assert.Equal(rows[1].Token, rows[0].ReplacedByToken);
        Assert.Equal(rows[0].FamilyId, rows[1].FamilyId);
        Assert.Null(rows[1].RevokedAt);
    }

    [Fact]
    public async Task ConcurrentUseOfOneToken_SucceedsOnce_AndLeavesNoActiveToken()
    {
        var token = await LoginAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RefreshAsync(token)));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized));
        Assert.DoesNotContain(await RowsAsync(), r => r.RevokedAt is null);
    }

    [Fact]
    public async Task ExpiredToken_IsRejected_AfterSevenDays()
    {
        var token = await LoginAsync();

        _clock.UtcNow = _clock.UtcNow.AddDays(7);

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(token)).StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshToken()
    {
        var token = await LoginAsync();

        var logout = await _client.PostAsJsonAsync("/api/auth/logout", new { refresh_token = token });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(token)).StatusCode);
    }

    [Theory]
    [InlineData("not-a-real-token", HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.BadRequest)]
    public async Task UnknownOrMissingToken_IsRejected(string token, HttpStatusCode expected)
    {
        Assert.Equal(expected, (await RefreshAsync(token)).StatusCode);
    }

    private async Task<string> LoginAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login",
            new { email = AuthTestSupport.Email, password = AuthTestSupport.Password });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!.RefreshToken;
    }

    private Task<HttpResponseMessage> RefreshAsync(string token) =>
        _client.PostAsJsonAsync("/api/auth/refresh", new { refresh_token = token });

    private async Task<string> RotateAsync(string token)
    {
        var response = await RefreshAsync(token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LoginResponse>())!.RefreshToken;
    }

    private async Task<List<RefreshToken>> RowsAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        return await db.RefreshTokens.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
    }

    private sealed class LogSink : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Enqueue(formatter(state, exception));
        public void Dispose() { }
    }
}
