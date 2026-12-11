using System.Net;
using System.Net.Http.Json;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuotesApi.Endpoints;
using QuotesApi.Extensions;

namespace QuotesApi.Tests.Integration;

/// <summary>
/// What App Insights receives is whatever reaches the OpenTelemetry pipeline. These tests check that pipeline
/// directly (in-memory exporter), so they run without Azure.
/// </summary>
[Collection(TelemetryCollection.Name)]
public class AppInsightsWiringTests
{
    [Fact]
    public async Task RequestLogs_ReachTheOpenTelemetryLogPipeline_WithTheRequestsTraceId()
    {
        // Arrange
        using var factory = new QuotesApiFactory();
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Ada Lovelace", "Imagination is the discovering faculty."));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var traceId = response.Headers.GetValues("X-Trace-Id").Single();

        // Serilog's one-line request summary is the record App Insights would show in "traces" for this request,
        // joined to its row in "requests" by operation_Id (= this trace id).
        var records = await factory.OtelLogs.WaitForAsync(traceId, IsRequestSummary);
        records.Should().Contain(r => IsRequestSummary(r), "Serilog forwards to the OpenTelemetry logger (writeToProviders)");
        var summary = records.First(IsRequestSummary);
        summary.SpanId.Should().NotBe(default(System.Diagnostics.ActivitySpanId), "it was written inside the request span");
        Attribute(summary, "StatusCode").Should().Be(201);
    }

    [Fact]
    public async Task WithoutAConnectionString_AzureMonitorIsNotConfigured()
    {
        // Arrange
        using var factory = new QuotesApiFactory();

        // Act
        var options = factory.Services.GetRequiredService<IOptionsMonitor<AzureMonitorOptions>>().CurrentValue;

        // Assert
        options.ConnectionString.Should().BeNull("tests and CI must not try to send telemetry anywhere");
    }

    [Fact]
    public async Task WithAConnectionString_AzureMonitorUsesIt_AndTheAppStillServesRequestsAndTraces()
    {
        // Arrange: a well-formed but fake connection string whose ingestion endpoint is a closed local port,
        // so exports fail quietly in the background and nothing leaves the machine.
        const string connectionString =
            "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:9/;LiveEndpoint=http://127.0.0.1:9/";
        using var factory = new QuotesApiFactory();
        factory.Settings[ObservabilityExtensions.AzureMonitorConnectionStringKey] = connectionString;
        using var client = await factory.NewAuthenticatedClientAsync();

        // Act
        var response = await client.PostAsJsonAsync("/api/quotes", new QuoteInputRequest("Grace Hopper", "It is easier to ask forgiveness than permission."));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var options = factory.Services.GetRequiredService<IOptionsMonitor<AzureMonitorOptions>>().CurrentValue;
        options.ConnectionString.Should().Be(connectionString);
        // The distro's defaults (5 traces/second, trace-based log sampling) dropped most requests and every
        // log line written inside a request in App Insights; we keep everything.
        options.TracesPerSecond.Should().BeNull("rate-limited sampling dropped requests under a small burst");
        options.SamplingRatio.Should().Be(1.0f);
        options.EnableTraceBasedLogsSampler.Should().BeFalse("it dropped every log line forwarded by Serilog");

        var traceId = response.Headers.GetValues("X-Trace-Id").Single();
        var records = await factory.OtelLogs.WaitForAsync(traceId, IsRequestSummary);
        records.Should().Contain(r => IsRequestSummary(r), "our own exporters keep working next to Azure Monitor's");
    }

    private static bool IsRequestSummary(OpenTelemetry.Logs.LogRecord record) =>
        Equals(Attribute(record, "RequestPath"), "/api/quotes") && Attribute(record, "StatusCode") is not null;

    private static object? Attribute(OpenTelemetry.Logs.LogRecord record, string key) =>
        record.Attributes?.FirstOrDefault(a => a.Key == key).Value;
}
