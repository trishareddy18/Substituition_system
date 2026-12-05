using System.Collections.Concurrent;

namespace SmartClassSubstitution.Api.Services;

public class LoginRateLimitService
{
    private sealed class AttemptRecord
    {
        public int Count { get; set; }
        public DateTime WindowStart { get; set; }
        public DateTime? LockedUntil { get; set; }
    }

    private readonly ConcurrentDictionary<string, AttemptRecord> _attempts = new();
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan WindowDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(1);

    public bool IsBlocked(string key, out int retryAfterSeconds)
    {
        retryAfterSeconds = 0;
        if (!_attempts.TryGetValue(key, out var rec))
            return false;

        lock (rec)
        {
            var now = DateTime.UtcNow;
            if (rec.LockedUntil.HasValue)
            {
                if (now < rec.LockedUntil.Value)
                {
                    retryAfterSeconds = (int)Math.Ceiling((rec.LockedUntil.Value - now).TotalSeconds);
                    return true;
                }
                rec.LockedUntil = null;
                rec.Count = 0;
                rec.WindowStart = now;
            }
            return false;
        }
    }

    public void RecordFailure(string key)
    {
        var now = DateTime.UtcNow;
        var rec = _attempts.GetOrAdd(key, _ => new AttemptRecord { Count = 0, WindowStart = now });
        lock (rec)
        {
            if (now - rec.WindowStart > WindowDuration)
            {
                rec.Count = 0;
                rec.WindowStart = now;
            }
            rec.Count++;
            if (rec.Count >= MaxFailedAttempts)
            {
                rec.LockedUntil = now.Add(LockoutDuration);
            }
        }
    }

    public void Reset(string key)
    {
        _attempts.TryRemove(key, out _);
    }
}
