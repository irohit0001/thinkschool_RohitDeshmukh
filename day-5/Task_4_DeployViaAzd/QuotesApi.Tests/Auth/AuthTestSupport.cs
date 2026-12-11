using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using QuotesApi.Data;
using QuotesApi.Models;

namespace QuotesApi.Tests.Auth;

/// <summary>Test-only JWT config and login helpers. The key is random per process, never a real secret.</summary>
public static class AuthTestSupport
{
    public const string Email = "tester@example.com";
    public const string Password = "correct horse battery staple";

    public static readonly string SigningKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    public static IWebHostBuilder UseTestJwt(this IWebHostBuilder builder, string? signingKey = null, int? accessTokenMinutes = null)
    {
        builder.UseSetting("Jwt:SigningKey", signingKey ?? SigningKey);
        // Never read a real Key Vault from tests, even if the developer's user-secrets set KeyVault:Uri.
        builder.UseSetting("KeyVault:Uri", "");
        if (accessTokenMinutes is { } m) builder.UseSetting("Jwt:AccessTokenLifetime", TimeSpan.FromMinutes(m).ToString());
        return builder;
    }

    public static async Task SeedUserAsync(
        this WebApplicationFactory<Program> factory,
        string email = Email,
        string scopes = "quotes.write")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<QuotesDbContext>();
        db.Users.Add(new User { Email = email, PasswordHash = BCrypt.Net.BCrypt.EnhancedHashPassword(Password), Scopes = scopes });
        await db.SaveChangesAsync();
    }

    public static async Task<string> LoginAsync(this HttpClient client, string email = Email, string password = Password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("access_token").GetString()!;
    }

    /// <summary>Seeds the test user, logs in through the real endpoint and attaches the bearer token.</summary>
    public static async Task AuthenticateAsync(this HttpClient client, WebApplicationFactory<Program> factory)
    {
        await factory.SeedUserAsync();
        var token = await client.LoginAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
}
