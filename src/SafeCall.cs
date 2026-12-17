using System.Collections.Concurrent;
using Vintagestory.API.Common;
namespace SeventhNightZombies;

// Crash guard for every mod entry point the engine calls (tick listeners,
// delayed callbacks, server events). In 1.22.7 an exception thrown from a game
// tick listener or callback without an error handler propagates into the
// server's main loop, and server events are invoked without a try/catch.
// One bad zombie, chunk or player must never take the whole server down, and
// a repeating failure must not flood the log every tick (that is lag too).
public static class SafeCall
{
    // Full stack trace on the first failure of each (site, exception type);
    // after that one summary line per LogEvery repeats.
    public const int LogEvery = 200;
    static readonly ConcurrentDictionary<string, long> counts = new();

    public static long Failures(string site) =>
        counts.Where(p => p.Key.StartsWith(site + "|", StringComparison.Ordinal)).Sum(p => p.Value);
    public static void ResetForTests() => counts.Clear();

    public static bool Run(ILogger log, string site, Action action)
    {
        try { action(); return true; }
        catch (Exception e) { Report(log, site, e); return false; }
    }

    public static void Report(ILogger log, string site, Exception e)
    {
        long n = counts.AddOrUpdate(site + "|" + e.GetType().FullName, 1, (_, c) => c + 1);
        if (log == null) return;
        try
        {
            if (n == 1)
            {
                log.Error("The Last Watch Zombies: {0} failed and was skipped; the server keeps running. Please report this:", site);
                log.Error(e);
            }
            else if (n % LogEvery == 0)
                log.Warning("The Last Watch Zombies: {0} has failed {1} times ({2}: {3}).", site, n, e.GetType().Name, e.Message);
        }
        catch { }
    }

    public static Action<float> Tick(ILogger log, string site, Action<float> action) =>
        dt => Run(log, site, () => action(dt));
}
