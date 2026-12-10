using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace QuotesApi.Tests.Integration;

/// <summary>An in-memory Serilog sink: keeps every event so a test can look at its properties.</summary>
public sealed class CapturedLogs : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> _events = new();

    public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);

    public IReadOnlyList<LogEvent> All => _events.ToArray();

    /// <summary>
    /// The request summary line is written after the response has been sent, so a test can read the response
    /// before that line exists. Waits (briefly) until an event matching the predicate has arrived.
    /// </summary>
    public async Task<LogEvent> WaitForAsync(Func<LogEvent, bool> match, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));
        while (true)
        {
            var found = All.FirstOrDefault(match);
            if (found is not null) return found;
            if (DateTime.UtcNow > deadline) throw new TimeoutException("No matching log event was written.");
            await Task.Delay(20);
        }
    }

    public IReadOnlyList<LogEvent> ForTrace(string traceId) =>
        All.Where(e => HasTraceId(e, traceId)).ToArray();

    public static bool HasTraceId(LogEvent e, string traceId) =>
        e.Properties.TryGetValue("TraceId", out var v) && v is ScalarValue { Value: string s } && s == traceId;
}
