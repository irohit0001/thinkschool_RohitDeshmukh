using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using QuotesApi.Infrastructure;

namespace QuotesApi.Extensions;

public static class ObservabilityExtensions
{
    /// <summary>
    /// One trace per request: a server span from ASP.NET Core, a child span per EF Core command and per outgoing
    /// HttpClient call, plus the app's own spans (Telemetry.Source). The trace id is the same W3C id that
    /// CorrelationIdMiddleware puts on every Serilog line, so logs and traces join on it.
    ///
    /// Spans are exported over OTLP only when an endpoint is configured (OTEL_EXPORTER_OTLP_ENDPOINT, e.g.
    /// http://localhost:4317 for Jaeger or the Aspire dashboard). Without one, tests and CI do not try to reach a
    /// collector that is not there.
    /// </summary>
    public static IServiceCollection AddQuotesTracing(this IServiceCollection services, IConfiguration configuration)
    {
        var otlpEndpoint = configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(Telemetry.ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(Telemetry.ServiceName)
                    .AddAspNetCoreInstrumentation()
                    .AddEntityFrameworkCoreInstrumentation()
                    .AddHttpClientInstrumentation();

                if (!string.IsNullOrWhiteSpace(otlpEndpoint))
                {
                    tracing.AddOtlpExporter();
                }
            });

        return services;
    }
}
