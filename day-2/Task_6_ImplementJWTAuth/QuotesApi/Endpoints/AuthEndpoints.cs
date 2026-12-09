using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using QuotesApi.Data;
using QuotesApi.Infrastructure;

namespace QuotesApi.Endpoints;

public sealed class AuthEndpointsLogCategory;

public static class AuthEndpoints
{
    // A valid BCrypt hash of a random value, verified against when the email is unknown so
    // "no such user" costs the same as "wrong password".
    private static readonly string DummyHash = BCrypt.Net.BCrypt.EnhancedHashPassword(Guid.NewGuid().ToString("N"));

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/login", async Task<IResult> (
            LoginRequest request,
            QuotesDbContext db,
            TokenService tokens,
            ILogger<AuthEndpointsLogCategory> logger,
            CancellationToken ct) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(request.Email)) errors["Email"] = ["Email is required."];
            if (string.IsNullOrEmpty(request.Password)) errors["Password"] = ["Password is required."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var email = request.Email!.Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

            var valid = BCrypt.Net.BCrypt.EnhancedVerify(request.Password!, user?.PasswordHash ?? DummyHash);
            if (user is null || !valid)
            {
                logger.LogWarning("Failed login attempt");
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password.");
            }

            var issued = tokens.Issue(user);
            user.RefreshTokenHash = issued.RefreshTokenHash;
            user.RefreshTokenExpiresAt = issued.RefreshTokenExpiresAt;
            await db.SaveChangesAsync(ct);

            logger.LogInformation("User {UserId} logged in", user.Id);
            return Results.Ok(new LoginResponse(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds));
        }).AllowAnonymous();

        return app;
    }
}

public sealed record LoginRequest(string? Email, string? Password);

public sealed record LoginResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);
