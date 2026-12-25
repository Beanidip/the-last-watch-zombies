using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

// Drives the mod on a real server with stand-in players (no game client): every
// line starting with "QA" in the server log is a result. Uses reflection for
// anything that older versions of the mod do not have, so two versions can be
// measured with the same script.
//   QA_PLAYERS  stand-in players, one per zone (default 300)
//   QA_BOOT     1 = play through a day, 2 = check what a restart brought back
public class LastWatchQa : ModSystem
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    ICoreServerAPI api;
    SeventhNightSystem core;
    LastWatchZones zones;
    readonly List<QaPlayer> bodies = new();
    IPlayer[] online = Array.Empty<IPlayer>();
    readonly Dictionary<string, IPlayer> byUid = new();
    int players, side;
    WatchZone corner;

    readonly Stopwatch clock = Stopwatch.StartNew();
    double lastTick; readonly List<double> gaps = new();

    public override double ExecuteOrder() => 5;
    public override void StartServerSide(ICoreServerAPI sapi)
    {
        api = sapi;
        players = int.TryParse(Environment.GetEnvironmentVariable("QA_PLAYERS"), out int n) ? n : 300;
        api.Event.RegisterGameTickListener(_ =>
        {
            double now = clock.Elapsed.TotalMilliseconds;
            if (lastTick > 0) gaps.Add(now - lastTick);
            lastTick = now;
        }, 1);
        api.Event.OnEntitySpawn += Keep;
        api.Event.OnEntityLoaded += Keep;
        api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () => Guard("start", Start));
    }
    // No client is near, so the engine would put the creatures to sleep.
    static void Keep(Entity e) { if (e is Zombie) { e.AlwaysActive = true; e.State = EnumEntityState.Active; } }

    void Log(string text) => api.Logger.Notification("QA " + text);
    void Guard(string step, Action action)
    {
        try { action(); }
        catch (Exception e) { api.Logger.Error("QA FAIL in " + step + ": " + e); }
    }
    void After(double seconds, string step, Action action) => api.Event.RegisterCallback(_ => Guard(step, action), (int)(seconds * 1000));

    void Start()
    {
        core = api.ModLoader.GetModSystem<SeventhNightSystem>();
        zones = api.ModLoader.GetModSystem<LastWatchZones>();
        Log($"mod {api.ModLoader.GetMod("seventhnightzombies").Info.Version}, world type {api.WorldManager.SaveGame.WorldType}, day {api.World.Calendar.TotalDays:0.00}, outbreak day {core.OutbreakDays:0.00}");
        if (Environment.GetEnvironmentVariable("QA_BOOT") == "2") { After(3, "restart", Restarted); return; }
        side = (int)Math.Ceiling(Math.Sqrt(players));
        int middle = (int)Math.Floor(api.WorldManager.MapSizeX / 2 / 96.0);
        corner = new WatchZone(0, middle - side / 2, middle - side / 2);
        var watch = Stopwatch.StartNew();
        // A few zones at a time: the engine's request queue holds 2,000 columns.
        void Request(int from)
        {
            for (int i = from; i < Math.Min(side * side, from + 10); i++)
            {
                int cx = (corner.X + i % side) * 3, cz = (corner.Z + i / side) * 3;
                api.WorldManager.LoadChunkColumnPriority(cx, cz, cx + 2, cz + 2, new ChunkLoadOptions { KeepLoaded = true });
            }
            if (from + 10 < side * side) After(1, "request", () => Request(from + 10));
        }
        Request(0);
        void Wait(int tries)
        {
            int loaded = 0, all = 0;
            for (int i = 0; i < side * side; i++, all++) if (Column(Spot(i)) != null) loaded++;
            if (loaded < all && tries < 170) { After(1, "wait", () => Wait(tries + 1)); return; }
            Log($"ground ready: {loaded}/{all} zones after {watch.Elapsed.TotalSeconds:0} s");
            After(2, "join", Join);
        }
        Wait(0);
    }
    (int X, int Z) Spot(int i) => ((corner.X + i % side) * 96 + 48, (corner.Z + i / side) * 96 + 48);
    IWorldChunk Column((int X, int Z) at) => api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(at.X, 1, at.Z, 0));

    void Join()
    {
        for (int i = 0; i < players; i++)
        {
            var (x, z) = Spot(i);
            string uid = "qa" + i;
            int y = api.World.BlockAccessor.GetRainMapHeightAt(new BlockPos(x, 0, z, 0)) + 1;
            var body = new QaPlayer { Alive = true, EntityId = 900000000 + i, Code = new AssetLocation("game:player") };
            typeof(Entity).GetProperty("Properties")!.SetValue(body, api.World.GetEntityType(new AssetLocation("game:player")).Clone());
            body.WatchedAttributes.SetString("playerUID", uid);
            body.Pos.SetPos(x + .5, y, z + .5);
            body.State = EnumEntityState.Active;
            var data = Fake.Make<IWorldPlayerData>((m, a) => m.Name switch { "get_CurrentGameMode" => EnumGameMode.Survival, "get_EntityPlayer" => body, "get_PlayerUID" => uid, _ => null });
            var player = Fake.Make<IServerPlayer>((m, a) =>
            {
                if (m.Name == "SendMessage" && body.PlayerUID == "qa0") Log("heard: " + a.OfType<string>().FirstOrDefault());
                return m.Name switch { "get_Entity" => body, "get_PlayerUID" => uid, "get_PlayerName" => uid, "get_WorldData" => data, "get_ConnectionState" => EnumClientState.Playing, _ => null };
            });
            byUid[uid] = player;
            bodies.Add(body);
        }
        online = byUid.Values.ToArray();
        // The mod sees the stand-ins through its own server handle; everything
        // else goes to the real world.
        var real = api.World;
        var world = Fake.Make<IServerWorldAccessor>((m, a) => m.Name switch
        {
            "get_AllOnlinePlayers" or "get_AllPlayers" => online,
            "PlayerByUid" => a[0] is string uid && byUid.TryGetValue(uid, out var p) ? p : null,
            "PlaySoundFor" => Fake.Skip,
            _ => m.Invoke(real, a) ?? Fake.Skip
        });
        var known = Enumerable.Range(0, players).ToDictionary(i => "qa" + i, _ => (IServerPlayerData)null);
        var realData = api.PlayerData;
        var data2 = Fake.Make<IPlayerDataManager>((m, a) => m.Name == "get_PlayerDataByUid" ? known : m.Invoke(realData, a) ?? Fake.Skip);
        var handle = Fake.Make<ICoreServerAPI>((m, a) => m.Name switch
        {
            "get_World" => world, "get_PlayerData" => data2, _ => m.Invoke(api, a) ?? Fake.Skip
        });
        foreach (var body in bodies)
        {
            body.World = world; body.Api = handle;
            Column(((int)body.Pos.X, (int)body.Pos.Z));
            api.World.BlockAccessor.GetChunkAtBlockPos(body.Pos.AsBlockPos)?.AddEntity(body);
            ((ConcurrentDictionary<long, Entity>)api.World.LoadedEntities)[body.EntityId] = body;
        }
        core.Server = handle;
        typeof(LastWatchZones).GetField("sapi", Hidden)!.SetValue(zones, handle);
        core.Settings.PerformanceDiagnostics = true; core.Profiler.Enabled = true;
        SetIfPresent("ActiveZombiesPerExtraPlayer", 0); // same 250 for every version first
        Log($"{players} players joined, one per zone");
        for (int round = 0; round < 3; round++)
            foreach (var body in bodies) core.Population.AddPending(new Vec3d(body.Pos.X + 25, body.Pos.Y, body.Pos.Z), 0, false);
        Log($"asked to store {players * 3} zombies, stored {Stored()}");
        ToHour(17.8);
        After(1, "roll", () =>
        {
            gaps.Clear();
            // 0.2 in-game hours at 60x = 12 s to 18:00.
            After(25, "roll result", () => { Frames("sunset roll (18:00), " + players + " zones in use"); Night(); });
        });
    }
    long Stored() => ((ZombiePopulation)core.Population).DormantCount;
    void SetIfPresent(string field, object value) => typeof(Config).GetField(field)?.SetValue(core.Settings, value);
    void ToHour(double hour)
    {
        double now = api.World.Calendar.HourOfDay, add = hour - now;
        if (add < 0) add += 24;
        api.World.Calendar.Add((float)add);
    }
    static double At(List<double> sorted, double share) => sorted.Count == 0 ? 0 : sorted[(int)Math.Min(sorted.Count - 1, sorted.Count * share)];
    void Frames(string what)
    {
        var sorted = gaps.OrderBy(g => g).ToList();
        Log($"ticks | {what} | {sorted.Count} ticks, typical {At(sorted, .5):0} ms, slowest 1% {At(sorted, .99):0} ms, worst {At(sorted, 1):0} ms");
        gaps.Clear();
    }
    void Crowd(string what)
    {
        var living = api.World.LoadedEntities.Values.OfType<Zombie>().Where(z => z.Alive && !z.IsDormant).ToList();
        var target = typeof(Zombie).GetField("target", Hidden)!;
        int hunting = living.Count(z => target.GetValue(z) != null);
        var perZone = living.GroupBy(z => WatchZone.FromBlock((int)z.Pos.X, (int)z.Pos.Z, 0)).Select(g => g.Count()).ToList();
        Log($"crowd | {what} | {living.Count} zombies up (counted {core.ActiveZombieCount}), {hunting} hunting, in {perZone.Count} of {players} zones, most in one {perZone.DefaultIfEmpty().Max()}, stored {Stored()}, bites {bodies.Sum(b => b.Bites)}");
    }
    void Night()
    {
        Crowd("after the roll");
        After(45, "night", () =>
        {
            Frames("ordinary night"); Crowd("ordinary night");
            Cost(() =>
            {
                Call(core, "BeginHorde", true);
                Frames("the tick that starts a horde");
                After(12, "horde", () =>
                {
                    Frames("first 12 s of the horde"); Crowd("12 s into the horde");
                    After(20, "horde 2", () => { Frames("horde, 12 to 32 s"); Crowd("32 s into the horde"); Bigger(); });
                });
            });
        });
    }
    void Cost(Action then)
    {
        api.InjectConsole("/stats");
        then();
    }
    // Only versions whose cap follows the players: raise it and look again.
    void Bigger()
    {
        if (typeof(Config).GetField("ActiveZombiesPerExtraPlayer") == null) { Saving(); return; }
        SetIfPresent("ActiveZombiesPerExtraPlayer", 1);
        Call(core, "SpawnHordeWave", false);
        After(15, "bigger", () =>
        {
            gaps.Clear();
            After(20, "bigger 2", () => { Frames("horde with the cap that follows the players"); Crowd("bigger cap"); Cost(Saving); });
        });
    }
    void Saving()
    {
        var ledger = (HashSet<WatchZone>)typeof(LastWatchZones).GetField("exploredZones", Hidden)!.GetValue(zones)!;
        lock (typeof(LastWatchZones).GetField("exploredLock", Hidden)!.GetValue(zones)!)
            for (int x = 0; x < 400; x++) for (int z = 0; z < 400; z++) ledger.Add(new WatchZone(0, x, z));
        for (int i = 1; i <= 3; i++)
        {
            var watch = Stopwatch.StartNew();
            Call(zones, "Save");
            Log($"save {i} with {ledger.Count} explored zones: {watch.Elapsed.TotalMilliseconds:0.0} ms, {(api.WorldManager.SaveGame.GetData("seventhnightzombies-lastwatch-zones-v1")?.Length ?? 0) / 1024} KB");
        }
        // Dawn: what is left standing a few minutes into the day.
        Call(core, "EndHordeForQa");
        typeof(SeventhNightSystem).GetField("hordeUntilMs", Hidden)!.SetValue(core, 0L);
        ToHour(8);
        foreach (var body in bodies.Skip(players / 2)) body.Alive = false; // half the players go to bed or underground
        After(75, "dawn", () => { Crowd("75 s after 08:00, half the players gone"); Finish(); });
    }
    void Finish()
    {
        Log($"state before the restart: stored {Stored()}, explored {zones.ExploredZoneCountForQa()}");
        // Stand-ins must not reach the save.
        foreach (var body in bodies)
        {
            api.World.BlockAccessor.GetChunkAtBlockPos(body.Pos.AsBlockPos)?.RemoveEntity(body.EntityId);
            ((ConcurrentDictionary<long, Entity>)api.World.LoadedEntities).TryRemove(body.EntityId, out _);
        }
        online = Array.Empty<IPlayer>();
        Log("DONE");
        After(1, "stop", () => api.Server.ShutDown());
    }
    void Restarted()
    {
        Log($"state after the restart: stored {Stored()}, explored {zones.ExploredZoneCountForQa()}, zombies up {core.ActiveZombieCount}");
        Log("DONE");
        After(1, "stop", () => api.Server.ShutDown());
    }
    static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, Hidden)?.Invoke(o, args);
}

static class QaExtensions
{
    public static int ExploredZoneCountForQa(this LastWatchZones zones) => ((HashSet<WatchZone>)typeof(LastWatchZones)
        .GetField("exploredZones", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(zones)!).Count;
}

// A player body that stands still, cannot be hurt and counts its bites.
public class QaPlayer : EntityPlayer
{
    public int Bites;
    public override bool StoreWithChunk => false;
    public override void OnGameTick(float dt) { }
    public override bool ReceiveDamage(DamageSource source, float damage) { Bites++; return true; }
}

public class Fake : DispatchProxy
{
    public static readonly object Skip = new();
    public System.Func<MethodInfo, object[], object> Handler;
    protected override object Invoke(MethodInfo m, object[] a)
    {
        object result = Handler(m, a);
        if (ReferenceEquals(result, Skip)) result = null;
        return result ?? (m.ReturnType.IsValueType && m.ReturnType != typeof(void) ? Activator.CreateInstance(m.ReturnType) : null);
    }
    public static T Make<T>(System.Func<MethodInfo, object[], object> handler) where T : class
    { var proxy = Create<T, Fake>(); ((Fake)(object)proxy).Handler = handler; return proxy; }
}
