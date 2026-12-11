namespace ChessSever.Services;

// A small, bounded fixed-window limiter. Expired keys are removed; live keys are never evicted.
public sealed class AttemptLimiter(TimeProvider? time = null, int capacity = 2048)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Window> _windows = new(StringComparer.Ordinal);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private sealed record Window(DateTimeOffset Until, int Count);

    public bool Take(string key, int limit, TimeSpan interval)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            foreach (string expired in _windows.Where(x => x.Value.Until <= now).Select(x => x.Key).ToArray())
                _windows.Remove(expired);
            if (_windows.TryGetValue(key, out var window))
            {
                if (window.Count >= limit) return false;
                _windows[key] = window with { Count = window.Count + 1 };
                return true;
            }
            if (_windows.Count >= capacity) return false;
            _windows[key] = new Window(now + interval, 1);
            return true;
        }
    }
}
