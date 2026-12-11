using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class ObservabilityExtensions
{
    /// <summary>Configuration key of the App Insights connection string. In Key Vault the secret is named
    /// "AzureMonitor--ConnectionString": the Key Vault provider turns "--" into ":".</summary>
    public const string AzureMonitorConnectionStringKey = "AzureMonitor:ConnectionString";

    /// <summary>
    /// One OpenTelemetry pipeline for the three signals:
    /// - traces: a server span per request, a child span per EF Core command and HttpClient call, plus the app's
    ///   own spans (Telemetry.Source). Same W3C trace id that CorrelationIdMiddleware puts on every Serilog line.
    /// - metrics: request duration/count (ASP.NET Core) and outgoing HTTP metrics.
    /// - logs: Serilog forwards every event to the OpenTelemetry logger (writeToProviders in Program.cs), so a
    ///   log record carries the trace id and span id of the request that wrote it.
    ///
    /// Where it goes depends on configuration only, never on code changes:
    /// - AzureMonitor:ConnectionString set (from Key Vault in Azure) -> App Insights, via the Azure Monitor distro.
    /// - OTEL_EXPORTER_OTLP_ENDPOINT set (Jaeger, Aspire dashboard) -> OTLP.
    /// - neither (tests, CI) -> nothing is exported, nothing tries to reach a collector.
    /// </summary>
    public static IServiceCollection AddQuotesObservability(this IServiceCollection services, IConfiguration configuration)
    {
        var otlpEndpoint = configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        var azureMonitorConnectionString = configuration[AzureMonitorConnectionStringKey];
        var useOtlp = !string.IsNullOrWhiteSpace(otlpEndpoint);

        var otel = services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(Telemetry.ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(Telemetry.ServiceName)
                    .AddAspNetCoreInstrumentation()
                    .AddEntityFrameworkCoreInstrumentation()
                    .AddHttpClientInstrumentation();
                if (useOtlp) tracing.AddOtlpExporter();
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation();
                if (useOtlp) metrics.AddOtlpExporter();
            })
            .WithLogging(logging =>
            {
                if (useOtlp) logging.AddOtlpExporter();
            });

        if (!string.IsNullOrWhiteSpace(azureMonitorConnectionString))
        {
            // Adds the App Insights exporters for traces, metrics and logs (plus Live Metrics). Its own
            // ASP.NET Core / HttpClient instrumentation overlaps ours; OpenTelemetry registers each only once.
            otel.UseAzureMonitor(options =>
            {
                options.ConnectionString = azureMonitorConnectionString;
                // The distro defaults to rate-limited sampling (5 traces/second), and logs that belong to a
                // dropped trace are dropped too. This API's traffic is small: keep every request, so a reported
                // X-Trace-Id can always be found in App Insights with its SQL and log lines.
                options.TracesPerSecond = null;
                options.SamplingRatio = 1.0f;
                options.EnableTraceBasedLogsSampler = false;
            });
        }

        return services;
    }
}
