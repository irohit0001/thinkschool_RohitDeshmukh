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
            RefreshTokenService refreshTokens,
            ILogger<AuthEndpointsLogCategory> logger,
            CancellationToken ct) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(request.Email)) errors["Email"] = ["Email is required."];
            if (string.IsNullOrEmpty(request.Password)) errors["Password"] = ["Password is required."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var email = request.Email!.Trim().ToLowerInvariant();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

            // BCrypt is slow on purpose (it is most of a login's time), and no instrumentation sees it, so give it
            // its own span. No tags: the email and whether the user exists must not end up in traces.
            bool valid;
            using (Telemetry.Source.StartActivity("verify-password"))
            {
                valid = BCrypt.Net.BCrypt.EnhancedVerify(request.Password!, user?.PasswordHash ?? DummyHash);
            }
            if (user is null || !valid)
            {
                logger.LogWarning("Failed login attempt");
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password.");
            }

            var issued = await refreshTokens.StartAsync(user, ct);

            logger.LogInformation("User {UserId} logged in", user.Id);
            return Results.Ok(new LoginResponse(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds));
        }).AllowAnonymous();

        app.MapPost("/api/auth/refresh", async Task<IResult> (
            RefreshRequest request,
            RefreshTokenService refreshTokens,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken)) return MissingToken();

            var issued = await refreshTokens.RotateAsync(request.RefreshToken, ct);

            // Same answer for unknown, expired, revoked and reused tokens.
            return issued is null
                ? Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid refresh token. Sign in again.")
                : Results.Ok(new LoginResponse(issued.AccessToken, issued.RefreshToken, issued.ExpiresInSeconds));
        }).AllowAnonymous();

        app.MapPost("/api/auth/logout", async Task<IResult> (
            RefreshRequest request,
            RefreshTokenService refreshTokens,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.RefreshToken)) return MissingToken();

            await refreshTokens.RevokeAsync(request.RefreshToken, ct);
            return Results.NoContent();
        }).AllowAnonymous();

        return app;
    }

    private static IResult MissingToken() => Results.ValidationProblem(
        new Dictionary<string, string[]> { ["refresh_token"] = ["Refresh token is required."] });
}

public sealed record LoginRequest(string? Email, string? Password);

public sealed record RefreshRequest(
    [property: JsonPropertyName("refresh_token")] string? RefreshToken);

public sealed record LoginResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);
