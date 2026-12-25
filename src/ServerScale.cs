using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace SeventhNightZombies;

// Rules for busy servers (2.10): who gets the limited room, and how much there is.
public static class ServerScaleRules
{
    // Players beyond this many add room; smaller servers keep the plain caps.
    public const int CapBaselinePlayers = 50;
    public const int StoreBaselinePlayers = 10;

    // Active cap for the players online now. 0 stays "no cap".
    public static int ActiveCap(int baseCap, int perExtraPlayer, int ceiling, int survivalPlayers)
    {
        if (baseCap <= 0) return 0;
        long extra = (long)Math.Max(0, survivalPlayers - CapBaselinePlayers) * Math.Max(0, perExtraPlayer);
        return (int)Math.Min(Math.Max(baseCap, ceiling), baseCap + extra);
    }

    // Storage costs no CPU, so it follows everyone who has ever played here.
    // It never shrinks when people log off (that would delete the dead).
    public static long StoreCap(int baseCap, int perExtraPlayer, int knownPlayers) =>
        baseCap <= 0 ? 0 : baseCap + (long)Math.Max(0, knownPlayers - StoreBaselinePlayers) * Math.Max(0, perExtraPlayer);

    // Fair shares: once more than 60% of the active room is used, a zone may only
    // add zombies while it holds less than an equal share (never below 3).
    public const double ShareFrom = .6;
    public const int MinimumShare = 3;
    public static int ZoneShare(int cap, int occupiedZones) =>
        cap <= 0 ? int.MaxValue : Math.Max(MinimumShare, cap / Math.Max(1, occupiedZones));
    public static bool ZoneMayAdd(int activeInZone, int activeTotal, int cap, int occupiedZones) =>
        cap <= 0 || activeTotal < cap * ShareFrom || activeInZone < ZoneShare(cap, occupiedZones);

    // Seconds between one zombie's looks for prey. With more zombies than the
    // shared budget can serve, everyone waits a little longer instead of the
    // last ones never looking at all.
    public static double ScanInterval(double configured, int activeZombies, int scansPerSecond) =>
        scansPerSecond <= 0 ? configured : Math.Max(configured, activeZombies * 1.1 / scansPerSecond);
}

// A horde wave waiting to be placed. Players take turns, one zombie each, so
// the wave is even when the cap runs out, and the terrain search is spread over
// many ticks instead of freezing the server at 17:55.
public sealed class HordeWaveQueue
{
    public sealed class Entry
    {
        public string Uid;
        // Need: how many of the wanted must arrive (the opening wave's promise);
        // what is short of it is tried again later. 0 = none.
        public int Wanted, Placed, Failures, Need;
        public int Missing => Math.Max(0, Wanted - Placed);
    }
    // A player whose surroundings refuse this many tries in a row is skipped for
    // the wave (a full search is the expensive case).
    public const int MaxFailures = 2;
    readonly Queue<Entry> waiting = new();
    public int Count => waiting.Count;
    public void Clear() => waiting.Clear();
    public void Add(string uid, int wanted, int need = 0)
    {
        if (!string.IsNullOrEmpty(uid) && wanted > 0) waiting.Enqueue(new Entry { Uid = uid, Wanted = wanted, Need = need });
    }

    // Tries at most `budget` placements. `place` returns true (placed), false (no
    // room there) or null (the player is gone, or nothing may spawn at all).
    // `done` hears about each player whose turn is over.
    public int Run(int budget, System.Func<string, bool?> place, Action<Entry> done)
    {
        int placed = 0;
        while (budget-- > 0 && waiting.TryDequeue(out var entry))
        {
            bool? result = place(entry.Uid);
            if (result == true) { entry.Placed++; entry.Failures = 0; placed++; }
            else if (result == false) entry.Failures++;
            if (result == null || entry.Missing == 0 || entry.Failures >= MaxFailures) done?.Invoke(entry);
            else waiting.Enqueue(entry);
        }
        return placed;
    }
}

public partial class SeventhNightSystem
{
    // ---- caps that follow the server's size
    int survivalPlayersOnline;
    long knownPlayersCheckedMs = -1;
    int knownPlayers;
    public int ActiveCap => ServerScaleRules.ActiveCap(Settings.MaxActiveZombies, Settings.ActiveZombiesPerExtraPlayer,
        Settings.ActiveZombieCeiling, survivalPlayersOnline);
    public long StoreCap => ServerScaleRules.StoreCap(Settings.DormantPopulationCap, Settings.StoredZombiesPerExtraPlayer, KnownPlayers());
    int KnownPlayers()
    {
        long now = Server?.World?.ElapsedMilliseconds ?? 0;
        if (knownPlayersCheckedMs >= 0 && now - knownPlayersCheckedMs < 60000 && now >= knownPlayersCheckedMs) return knownPlayers;
        knownPlayersCheckedMs = now;
        try { knownPlayers = Server?.PlayerData?.PlayerDataByUid?.Count ?? 0; }
        catch { /* keep the last known number */ }
        return knownPlayers;
    }
    internal void SetPlayerCountsForTests(int online, int known)
    { survivalPlayersOnline = online; knownPlayers = known; knownPlayersCheckedMs = Server.World.ElapsedMilliseconds; }

    public double PreyScanIntervalSeconds => ServerScaleRules.ScanInterval(Settings.AiPreyScanIntervalSeconds,
        activeZombieWeights.Count, Settings.AiPreyScansPerSecond);

    // ---- fair shares of the active room, recounted every wake pass
    readonly Dictionary<WatchZone, int> activeByZone = new();
    int occupiedZoneCount;
    internal void RecountActiveByZone(int occupiedZones)
    {
        occupiedZoneCount = occupiedZones;
        activeByZone.Clear();
        var loaded = Server.World.LoadedEntities;
        if (loaded == null) return;
        foreach (var (id, weight) in activeZombieWeights)
            if (loaded.TryGetValue(id, out var e))
            {
                var zone = ZoneOf(e);
                activeByZone[zone] = activeByZone.GetValueOrDefault(zone) + weight;
            }
    }
    static WatchZone ZoneOf(Entity e) => WatchZone.FromBlock((int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Z), e.Pos.Dimension);
    public int ActiveInZone(WatchZone zone) => activeByZone.GetValueOrDefault(zone);
    public bool ZoneMayAddActive(WatchZone zone) =>
        ServerScaleRules.ZoneMayAdd(ActiveInZone(zone), activeZombieWeightSum, ActiveCap, occupiedZoneCount);
    void NoteActiveAdded(WatchZone zone, int weight) => activeByZone[zone] = activeByZone.GetValueOrDefault(zone) + weight;

    // ---- storage that is full says so, once per in-game day
    long storeFullLoggedDay = long.MinValue;
    long discardedSinceLog;
    internal void OnStoreFull()
    {
        Profiler?.Count("dormant.capDiscarded");
        discardedSinceLog++;
        long day = (long)Math.Floor(Server?.World?.Calendar?.TotalDays ?? 0);
        if (day == storeFullLoggedDay) return;
        storeFullLoggedDay = day;
        Server?.Logger?.Warning("The Last Watch Zombies: storage is full ({0} of {1}); {2} settled zombie(s) were removed instead of stored since the last notice. Raise it with /zombieconfig dormantpopulationcap, or storedperplayer for busy servers.",
            Population is ZombiePopulation p ? p.NaturalDormantCount : 0, StoreCap, discardedSinceLog);
        discardedSinceLog = 0;
    }

    // ---- horde waves placed a few zombies per slice
    public const int HordeSliceIntervalMs = 100;
    readonly HordeWaveQueue hordeQueue = new();
    internal HordeWaveQueue PendingHorde => hordeQueue;
    bool? PlaceHordeZombie(string uid)
    {
        if (SpawnsPaused || ActiveZombieCapReached || !Horde) return null;
        if (Server.World.PlayerByUid(uid) is not IServerPlayer player || player.Entity == null ||
            !IsTarget(player.Entity) || player.Entity.Pos.Dimension != 0) return null;
        return TrySpawnNear(player.Entity, Settings.SpawnMinDistance, Settings.SpawnMaxDistance, isHordeSpawn: true);
    }
    internal int RunHordeSlice(int budget)
    {
        if (hordeQueue.Count == 0) return 0;
        using var timing = Profiler.Measure("horde.slice");
        int placed = hordeQueue.Run(budget, PlaceHordeZombie, entry =>
        {
            int missing = entry.Need - entry.Placed;
            if (missing > 0) pendingOpeningZombies[entry.Uid] = missing;
        });
        NoteHordePlaced(placed);
        return placed;
    }
    void HordeSliceTick(float dt)
    {
        if (hordeQueue.Count == 0) return;
        if (!Horde || SpawnsPaused) { hordeQueue.Clear(); return; }
        RunHordeSlice(Settings.HordePlacementsPerSlice);
    }
}
