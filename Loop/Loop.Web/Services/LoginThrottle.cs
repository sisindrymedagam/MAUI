using System.Collections.Concurrent;

namespace Loop.Web.Services;

/// <summary>
/// After 5 wrong passwords, each further try waits longer (30 s, doubling, up to 15 min).
/// Tracked per email and per address. In memory: a restart resets it, which is acceptable for a family server.
/// </summary>
public class LoginThrottle
{
    private record Entry(int Failures, DateTime LastFailure);

    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private readonly TimeProvider _time;

    public LoginThrottle(TimeProvider time) => _time = time;

    private static string[] Keys(string email, string? address) =>
        [$"e:{email.Trim().ToLowerInvariant()}", $"a:{address ?? "?"}"];

    private TimeSpan Wait(Entry e)
    {
        if (e.Failures < 5) return TimeSpan.Zero;
        double seconds = Math.Min(30 * Math.Pow(2, e.Failures - 5), 15 * 60);
        TimeSpan left = e.LastFailure.AddSeconds(seconds) - _time.GetUtcNow().UtcDateTime;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>How long the caller must wait before trying again (zero if allowed).</summary>
    public TimeSpan RetryAfter(string email, string? address) =>
        Keys(email, address).Select(k => _entries.TryGetValue(k, out Entry? e) ? Wait(e) : TimeSpan.Zero).Max();

    public void Fail(string email, string? address)
    {
        DateTime now = _time.GetUtcNow().UtcDateTime;
        foreach (string k in Keys(email, address))
        {
            _entries.AddOrUpdate(k, new Entry(1, now), (_, e) => new Entry(e.Failures + 1, now));
        }
    }

    public void Succeed(string email, string? address)
    {
        _entries.TryRemove(Keys(email, address)[0], out _);
    }
}
