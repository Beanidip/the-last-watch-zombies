using System.Diagnostics;
namespace SeventhNightZombies;

// Per-world token buckets, shared by all zombies. No global static state.
// Each bucket refills continuously at `limit` per second and holds at most a
// tenth of a second's worth, so a whole second's budget can never be spent in
// one server tick. Over any window the long-run rate stays <= limit per second.
public sealed class WorkBudget
{
    readonly Bucket scans = new(), routes = new();
    public bool TakeScan(long now, int limit) => scans.Take(now, limit);
    public bool TakeRoute(long now, int limit) => routes.Take(now, limit);
    public static int BurstFor(int limit) => Math.Max(1, limit / 10);
    sealed class Bucket
    {
        long last = -1; double tokens;
        public bool Take(long now, int limit)
        {
            if (limit <= 0) return false;
            int burst = BurstFor(limit);
            if (last < 0 || now < last) { last = now; tokens = burst; }
            else { tokens = Math.Min(burst, tokens + (now - last) * limit / 1000.0); last = now; }
            if (tokens < 1) return false;
            tokens -= 1; return true;
        }
    }
}

public sealed class WorkProfiler
{
    public bool Enabled;
    readonly Dictionary<string, (long Calls, double Total, double Max, long Items)> counters = new();
    public IDisposable Measure(string name) => Enabled ? new Sample(this, name) : Empty.Instance;
    public void Count(string name, long items = 1)
    {
        if (!Enabled) return;
        var c = counters.GetValueOrDefault(name);
        counters[name] = (c.Calls, c.Total, c.Max, c.Items + items);
    }
    void Record(string name, double ms)
    {
        var c = counters.GetValueOrDefault(name);
        counters[name] = (c.Calls + 1, c.Total + ms, Math.Max(c.Max, ms), c.Items);
    }
    public string Report() => !Enabled
        ? "Diagnostics disabled. Use /zombiediagnostics on, then check /zombieperf again later."
        : "Zombie work since diagnostics were enabled: " + string.Join("; ", counters.OrderBy(p => p.Key).Select(p =>
            $"{p.Key}: calls={p.Value.Calls}, total={p.Value.Total:0.##}ms, max={p.Value.Max:0.##}ms, items={p.Value.Items}"));
    sealed class Sample : IDisposable
    {
        readonly WorkProfiler owner; readonly string name; readonly long start = Stopwatch.GetTimestamp();
        public Sample(WorkProfiler owner, string name) { this.owner = owner; this.name = name; }
        public void Dispose() => owner.Record(name, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }
    sealed class Empty : IDisposable
    { public static readonly Empty Instance = new(); public void Dispose() { } }
}
