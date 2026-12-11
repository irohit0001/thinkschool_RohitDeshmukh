using System.Diagnostics;
using Serilog.Context;

namespace QuotesApi.Infrastructure;

/// <summary>
/// Puts one TraceId on every log line written while a request is handled, and returns it to the caller
/// in the X-Trace-Id header so a support ticket can quote it.
///
/// The id is the W3C trace id of the request's Activity, not HttpContext.TraceIdentifier: ASP.NET Core
/// starts that Activity for every request and continues it when the caller sends a traceparent header,
/// and OpenTelemetry (next piece) uses the same id, so logs and traces join on one value.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Trace-Id";
    public const string PropertyName = "TraceId";

    public async Task InvokeAsync(HttpContext context)
    {
        var traceId = Activity.Current?.TraceId.ToHexString() ?? context.TraceIdentifier;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = traceId;
            return Task.CompletedTask;
        });

        // LogContext is stored in an AsyncLocal: everything awaited inside next() keeps the property, even code
        // that runs after an await. (The non-async "using (...) return next(context);" form works for the same
        // reason; a test that swaps it in still passes.)
        using (LogContext.PushProperty(PropertyName, traceId))
        {
            await next(context);
        }
    }
}
