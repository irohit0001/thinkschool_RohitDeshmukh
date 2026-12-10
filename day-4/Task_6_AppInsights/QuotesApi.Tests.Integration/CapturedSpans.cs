using System.Collections;
using System.Diagnostics;

namespace QuotesApi.Tests.Integration;

/// <summary>
/// A thread-safe list for the OpenTelemetry in-memory exporter: the exporter adds on the thread that ended the span
/// while the test reads, so every access takes the same lock.
/// </summary>
public sealed class CapturedSpans : ICollection<Activity>
{
    private readonly List<Activity> _items = new();

    public IReadOnlyList<Activity> ForTrace(string traceId)
    {
        lock (_items) return _items.Where(s => s.TraceId.ToHexString() == traceId).ToArray();
    }

    public void Add(Activity item) { lock (_items) _items.Add(item); }
    public void Clear() { lock (_items) _items.Clear(); }
    public bool Contains(Activity item) { lock (_items) return _items.Contains(item); }
    public void CopyTo(Activity[] array, int arrayIndex) { lock (_items) _items.CopyTo(array, arrayIndex); }
    public bool Remove(Activity item) { lock (_items) return _items.Remove(item); }
    public int Count { get { lock (_items) return _items.Count; } }
    public bool IsReadOnly => false;
    public IEnumerator<Activity> GetEnumerator() { lock (_items) return _items.ToList().GetEnumerator(); }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
