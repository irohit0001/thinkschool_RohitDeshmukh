namespace QuotesApi.Tests.Integration;

/// <summary>
/// Activities (spans) are process-wide: every listener in the test process sees every span.
/// AppInsightsWiringTests switches Azure Monitor on, and its processor tags all spans it sees
/// (e.g. "_MS.ProcessedByMetricExtractors"), including spans from TracingTests running in parallel.
/// Test classes in one xUnit collection never run at the same time, so the two cannot overlap.
/// </summary>
[CollectionDefinition(Name)]
public sealed class TelemetryCollection
{
    public const string Name = "Telemetry (process-wide spans)";
}
