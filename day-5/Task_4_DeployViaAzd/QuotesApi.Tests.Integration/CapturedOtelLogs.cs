using System.Collections;
using OpenTelemetry.Logs;

namespace QuotesApi.Tests.Integration;

/// <summary>
/// Log records as the OpenTelemetry pipeline sees them: what an exporter (App Insights, OTLP) would send.
/// Thread-safe for the same reason as CapturedSpans. The in-memory exporter stores a copy of each record,
/// because the SDK reuses LogRecord objects once the export returns.
/// </summary>
public sealed class CapturedOtelLogs : ICollection<LogRecord>
{
    private readonly List<LogRecord> _items = new();

    public IReadOnlyList<LogRecord> ForTrace(string traceId)
    {
        lock (_items) return _items.Where(r => r.TraceId.ToHexString() == traceId).ToArray();
    }

    /// <summary>Records are exported in batches after the request ends, so poll briefly.</summary>
    public async Task<IReadOnlyList<LogRecord>> WaitForAsync(string traceId, Func<LogRecord, bool> match)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var records = ForTrace(traceId);
            if (records.Any(match)) return records;
            await Task.Delay(100);
        }
        return ForTrace(traceId);
    }

    public void Add(LogRecord item) { lock (_items) _items.Add(item); }
    public void Clear() { lock (_items) _items.Clear(); }
    public bool Contains(LogRecord item) { lock (_items) return _items.Contains(item); }
    public void CopyTo(LogRecord[] array, int arrayIndex) { lock (_items) _items.CopyTo(array, arrayIndex); }
    public bool Remove(LogRecord item) { lock (_items) return _items.Remove(item); }
    public int Count { get { lock (_items) return _items.Count; } }
    public bool IsReadOnly => false;
    public IEnumerator<LogRecord> GetEnumerator() { lock (_items) return _items.ToList().GetEnumerator(); }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
