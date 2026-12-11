using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace QuotesApi.Extensions;

/// <summary>
/// The API's one outbound HTTP dependency: Microsoft Entra ID. The Entra JwtBearer scheme downloads the
/// tenant's OpenID metadata and signing keys (JWKS) from login.microsoftonline.com and refreshes them about
/// once a day. If that download fails, every Entra token is rejected, so the call gets a resilience pipeline.
/// </summary>
public static class ResilienceExtensions
{
    /// <summary>Named HttpClient used as the Entra scheme's Backchannel.</summary>
    public const string EntraMetadataClient = "entra-metadata";

    /// <summary>Logger category for retry and circuit-breaker events, easy to filter in App Insights.</summary>
    public const string LoggerCategory = "QuotesApi.Resilience";

    /// <summary>Retries after the first attempt (so up to 4 calls in total).</summary>
    public const int MaxRetries = 3;

    /// <summary>
    /// Pipeline, outermost first (Polly v8 runs strategies in the order they are added):
    ///   1. total timeout 10 s  - caps the whole call, retries and backoff included
    ///   2. retry x3            - exponential backoff with jitter, transient failures only
    ///   3. circuit breaker     - opens at 50% failures over 30 s, then fails fast for 15 s
    ///   4. attempt timeout 3 s - one slow attempt cannot use up the whole budget
    /// </summary>
    public static IHttpClientBuilder AddEntraMetadataClient(this IServiceCollection services)
    {
        var client = services.AddHttpClient(EntraMetadataClient);

        client.AddResilienceHandler("default", (pipeline, context) =>
        {
            var logger = context.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);

            pipeline
                .AddTimeout(TimeSpan.FromSeconds(10))
                .AddRetry(new HttpRetryStrategyOptions
                {
                    // Defaults already retry only transient failures: HttpRequestException, timeouts,
                    // 408, 429 and 5xx. A 404 or 401 is not retried: asking again will not change the answer.
                    MaxRetryAttempts = MaxRetries,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,               // spreads retries so many replicas do not retry in lockstep
                    Delay = TimeSpan.FromMilliseconds(500), // ~0.5 s, 1 s, 2 s: fits inside the 10 s total
                    OnRetry = args =>
                    {
                        logger.LogWarning("Retry {Attempt} of {MaxAttempts} to {Client} after {Outcome}, waiting {Delay}", args.AttemptNumber + 1, MaxRetries, EntraMetadataClient, Describe(args.Outcome), args.RetryDelay);
                        return default;
                    },
                })
                .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
                {
                    FailureRatio = 0.5,
                    SamplingDuration = TimeSpan.FromSeconds(30),
                    // Default is 100 calls per window. Metadata is fetched rarely, so 100 would never be reached.
                    MinimumThroughput = 5,
                    BreakDuration = TimeSpan.FromSeconds(15),
                    OnOpened = args =>
                    {
                        logger.LogError("Circuit to {Client} OPEN for {BreakDuration}: calls fail fast without reaching Entra",
                            EntraMetadataClient, args.BreakDuration);
                        return default;
                    },
                    OnClosed = _ =>
                    {
                        logger.LogInformation("Circuit to {Client} closed again", EntraMetadataClient);
                        return default;
                    },
                })
                .AddTimeout(TimeSpan.FromSeconds(3));
        });

        return client;
    }

    /// <summary>Short text for a failed attempt: the status code, or the exception type.</summary>
    internal static string Describe(Outcome<HttpResponseMessage> outcome) =>
        outcome.Exception is { } ex
            ? ex.GetType().Name
            : $"{(int)outcome.Result!.StatusCode} {outcome.Result.StatusCode}";
}
