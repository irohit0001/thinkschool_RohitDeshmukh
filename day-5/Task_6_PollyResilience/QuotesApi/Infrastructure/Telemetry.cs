using System.Diagnostics;

namespace QuotesApi.Infrastructure;

/// <summary>
/// The app's own ActivitySource, for spans that automatic instrumentation cannot see (work that is neither an
/// incoming request, an EF query nor an outgoing HTTP call). Registered with AddSource(Telemetry.ServiceName).
/// StartActivity returns null when nothing is listening, hence the "activity?." everywhere it is used.
/// </summary>
public static class Telemetry
{
    public const string ServiceName = "QuotesApi";

    public static readonly ActivitySource Source = new(ServiceName);
}
