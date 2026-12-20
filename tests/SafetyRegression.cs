using System.Reflection;
using System.Runtime.CompilerServices;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Essentials;

// 2.4: crash guards on every engine entry point, smooth AI budgets, and never
// feeding a backed-up engine path queue (which the engine drains on the main thread).
public static class SafetyRegression
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    class CountingTraverser : WaypointsTraverser
    {
        public int Requests;
        public CountingTraverser(EntityAgent e) : base(e) { }
        public override bool NavigateTo_Async(Vec3d target, float movingSpeed, float targetDistance, Action OnGoalReached,
            Action OnStuck, Action onNoPath = null, int searchDepth = 999, int mhdistanceTolerance = 0, EnumAICreatureType? creatureType = null)
        { Requests++; return true; }
        public override void Stop() { }
    }

    public static void Run(Action<bool, string> check)
    {
        // ---- SafeCall: exceptions are contained, counted, and logged once.
        SafeCall.ResetForTests();
        int errors = 0, warnings = 0;
        var log = Fake.Make<ILogger>((m, a) =>
        {
            if (m.Name == "Error") errors++;
            if (m.Name == "Warning") warnings++;
            return null;
        });
        bool ok = SafeCall.Run(log, "test.site", () => throw new InvalidOperationException("boom"));
        check(!ok && SafeCall.Failures("test.site") == 1, "SafeCall contains an exception and reports failure");
        int errorsAfterFirst = errors;
        check(errorsAfterFirst >= 1, "first failure is logged with details");
        for (int i = 1; i < SafeCall.LogEvery; i++) SafeCall.Run(log, "test.site", () => throw new InvalidOperationException("boom"));
        check(errors == errorsAfterFirst && warnings == 1, "repeated failures log one summary per " + SafeCall.LogEvery + ", not every tick");
        check(SafeCall.Run(log, "test.ok", () => { }) && SafeCall.Failures("test.ok") == 0, "successful call passes through");
        float seen = -1;
        SafeCall.Tick(log, "test.tick", dt => seen = dt)(0.25f);
        check(seen == 0.25f, "tick wrapper forwards dt");
        bool threw = false;
        try { SafeCall.Tick(null, "test.nolog", _ => throw new Exception("x"))(1f); } catch { threw = true; }
        check(!threw, "guard survives a missing logger");

        // ---- every engine registration in the mod goes through the guard.
        var src = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "src");
        if (!Directory.Exists(src)) src = Path.Combine(Directory.GetCurrentDirectory(), "src");
        foreach (var file in Directory.GetFiles(src, "*.cs"))
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i], name = Path.GetFileName(file) + ":" + (i + 1);
                if (l.Contains("RegisterGameTickListener("))
                    check(l.Contains("SafeCall.Tick("), "tick listener guarded " + name);
                if (l.Contains("RegisterCallback(") && !l.Contains("ShutDown()"))
                    check(l.Contains("SafeCall.Tick(") || string.Join("\n", lines.Skip(i).Take(4)).Contains("try"),
                        "callback guarded " + name);
                if (System.Text.RegularExpressions.Regex.IsMatch(l, @"api\.Event\.(DidPlaceBlock|DidBreakBlock|OnEntitySpawn|OnEntityLoaded|PlayerDeath|ChunkColumnLoaded|PlayerDisconnect|PlayerRespawn|PlayerReady) \+="))
                    check(l.Contains("SafeCall.Run("), "event handler guarded " + name);
            }
        }

        // ---- RequestRoute waits while the engine path queue is backed up.
        long now = 1000;
        var world = Fake.Make<IServerWorldAccessor>((m, a) => m.Name switch
        { "get_ElapsedMilliseconds" => now, "get_Rand" => new Random(1), _ => null });
        var core = new SeventhNightSystem { Server = Fake.Make<ICoreServerAPI>((m, a) => m.Name == "get_World" ? world : null) };
        core.Settings.AiMaxQueuedPathSearches = 1;
        var z = new Zombie { Alive = true, World = world };
        typeof(Zombie).GetField("system", Hidden)!.SetValue(z, core);
        var nav = (CountingTraverser)RuntimeHelpers.GetUninitializedObject(typeof(CountingTraverser));
        typeof(Zombie).GetField("path", Hidden)!.SetValue(z, nav);
        var request = typeof(Zombie).GetMethod("RequestRoute", Hidden)!;
        bool Route() => (bool)request.Invoke(z, new object[] { new Vec3d(5, 65, 5), 0.03f, 1f, false, 800 })!;

        int queued = 3;
        core.PathQueueDepth = () => queued;
        check(!Route() && nav.Requests == 0, "no path search is queued while the engine queue is backed up");
        check(core.AiBudget.TakeRoute(now, core.Settings.AiRouteRequestsPerSecond), "a deferred request does not spend route budget");
        queued = 0; now += 1000;
        check(Route() && nav.Requests == 1, "route is requested once the queue is empty");
        check(!Route() && nav.Requests == 1, "a pending route is not requested twice");
        core.Settings.AiMaxQueuedPathSearches = 5; queued = 4;
        typeof(Zombie).GetField("routePending", Hidden)!.SetValue(z, false); now += 1000;
        check(Route() && nav.Requests == 2, "queue limit is configurable");
        var fresh = new SeventhNightSystem();
        check(fresh.PathQueueDepth() == 0, "missing engine pathfinder degrades to an empty queue");
        var cfg = new Config { AiMaxQueuedPathSearches = 0 }; cfg.Validate();
        check(cfg.AiMaxQueuedPathSearches == 1, "queue limit clamps to at least 1");
    }
}
