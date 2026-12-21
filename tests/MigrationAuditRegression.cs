using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

// 2.8: migration audit fixes (bells, livestock, hunting, settlement fade,
// creative noise, fire scan, rift-leak sample budget, sliced sunset scan,
// player presence cap).
static class MigrationAuditRegression
{
    public static void Run(Action<bool, string> check)
    {
        Bells(check);
        Livestock(check);
        Hunting(check);
        CreativeNoise(check);
        SettlementFade(check);
        PresenceCap(check);
        GroundPiles(check);
        RiftSampleBudget(check);
        SlicedScan(check);
        Settings(check);
    }

    static void Bells(Action<bool, string> check)
    {
        check(LastWatchZones.BellNoise(true, 1) == LastWatchZones.NoisePerBellRing &&
              LastWatchZones.BellNoise(true, 2) == LastWatchZones.NoisePerBellRing, "a bell ring (1 or 2 rings) adds noise once");
        check(LastWatchZones.BellNoise(true, 3) == 0, "the overrun ring adds no noise");
        check(LastWatchZones.BellNoise(false, 1) == 0, "no bell rang, no noise");
    }

    static Entity Animal(string code, int generation = 0, bool owned = false)
    {
        var e = new EntityAgent();
        typeof(Entity).GetProperty("Properties")!.SetValue(e, new EntityProperties { Code = new AssetLocation(code) });
        e.Code = new AssetLocation(code);
        if (generation > 0) e.WatchedAttributes.SetInt("generation", generation);
        if (owned) e.WatchedAttributes.SetString("ownedby", "someone");
        return e;
    }

    static void Livestock(Action<bool, string> check)
    {
        check(!LastWatchZones.IsDomesticated(Animal("game:sheep-bighorn-female")), "a wild animal is not livestock");
        check(LastWatchZones.IsDomesticated(Animal("game:sheep-bighorn-female", generation: 1)), "an animal bred in captivity is livestock");
        check(LastWatchZones.IsDomesticated(Animal("game:chicken-hen", owned: true)), "a tamed (owned) animal is livestock");
    }

    static void Hunting(Action<bool, string> check)
    {
        var hunter = new EntityPlayer();
        var byPlayer = new DamageSource { Source = EnumDamageSource.Player, SourceEntity = hunter, CauseEntity = hunter };
        check(LastWatchZones.IsHunt(Animal("game:deer-pampas-male"), byPlayer), "killing a deer is a hunt");
        check(LastWatchZones.IsHunt(Animal("game:chicken-rooster"), byPlayer), "killing a chicken is a hunt");
        foreach (var code in new[] { "game:wolf-male", "game:hyena-female", "game:beemob", "game:humanoid-trader-commodities",
                                     "game:drifter-normal", "game:locust-bronze", "game:bowtorn-normal", "game:shiver-surface" })
            check(!LastWatchZones.IsHunt(Animal(code), byPlayer), $"killing {code} is not a hunt");
    }

    static void CreativeNoise(Action<bool, string> check)
    {
        check(LastWatchZones.MakesNoise(EnumGameMode.Survival), "Survival players make block noise");
        check(!LastWatchZones.MakesNoise(EnumGameMode.Creative), "Creative players make no block noise");
        check(!LastWatchZones.MakesNoise(EnumGameMode.Spectator), "spectators make no block noise");
        check(!LastWatchZones.MakesNoise((IPlayer)null) && !LastWatchZones.MakesNoise((EnumGameMode?)null), "a block change with no player makes no noise");
    }

    static void SettlementFade(Action<bool, string> check)
    {
        var c = new Config();
        check(LastWatchZones.SettlementFade(0, c) == 1 && LastWatchZones.SettlementFade(3, c) == 1, "settlement pull is full for 3 idle sunsets");
        check(Math.Abs(LastWatchZones.SettlementFade(4, c) - (1 - 1 / 7.0)) < 1e-9, "the pull then fades over 7 sunsets");
        check(LastWatchZones.SettlementFade(10, c) == 0 && LastWatchZones.SettlementFade(500, c) == 0, "and ends at 0");
        check(LastWatchZones.SettlementFade(500, new Config { ZoneSettlementFadeDays = 0 }) == 1, "fade days 0 never fades (2.7 behaviour)");

        var world = new StabilityRegression.World();
        var director = StabilityRegression.Director(world, out var zones);
        var lived = new WatchZoneState { PermanentSettlement = true, SettlementIdleDays = 5 };
        lived.X = 0;
        var fort = new WatchZoneState { PermanentSettlement = true, SettlementIdleDays = 9 };
        fort.X = 1;
        fort.Strongholds.Add(new WatchBuilding { X = 40, Y = 64, Z = 1, StrongholdStrength = 50 });
        var empty = new WatchZoneState { PermanentSettlement = true, SettlementIdleDays = 2 };
        empty.X = 2;
        var wild = new WatchZoneState { SettlementIdleDays = 4 };
        wild.X = 3;
        foreach (var z in new[] { lived, fort, empty, wild }) zones[z.Key] = z;
        director.UpdateSettlementActivity(new HashSet<WatchZone> { lived.Key });
        check(lived.SettlementIdleDays == 0, "a player at sunset resets the settlement's idle days");
        check(fort.SettlementIdleDays == 0, "a stronghold keeps the settlement active");
        check(empty.SettlementIdleDays == 3, "an empty settlement counts one more idle sunset");
        check(wild.SettlementIdleDays == 0, "zones that are not settlements keep no idle count");
    }

    static void PresenceCap(Action<bool, string> check)
    {
        var c = new Config();
        check(Math.Abs(LastWatchZones.PlayerPresenceAttraction(1, c.ZonePlayerPresenceBonus, c.ZonePlayerPresenceMaxBonus) - .1) < 1e-9,
            "one player still adds 0.10");
        check(Math.Abs(LastWatchZones.PlayerPresenceAttraction(3, c.ZonePlayerPresenceBonus, c.ZonePlayerPresenceMaxBonus) - .3) < 1e-9 &&
              Math.Abs(LastWatchZones.PlayerPresenceAttraction(300, c.ZonePlayerPresenceBonus, c.ZonePlayerPresenceMaxBonus) - .3) < 1e-9,
            "player presence caps at +0.30 per zone");
        check(LastWatchZones.PlayerPresenceAttraction(5, .1, 0) == 0, "a cap of 0 turns presence off");
    }

    static void GroundPiles(Action<bool, string> check)
    {
        var world = new StabilityRegression.World();
        var director = StabilityRegression.Director(world, out _);
        for (int x = 0; x < 3; x++) for (int z = 0; z < 3; z++) world.LoadedColumns.Add((x, z));
        var scan = typeof(LastWatchZones).GetMethod("ScanActivityInLoadedZone", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int Fires() => (((int, int))scan.Invoke(director, new object[] { new WatchZone(0, 0, 0) })!).Item2;
        var pile = (BlockEntityGroundStorage)RuntimeHelpers.GetUninitializedObject(typeof(BlockEntityGroundStorage));
        pile.Pos = new BlockPos(10, 61, 10, 0);
        pile.Block = new Block { Code = new AssetLocation("game:groundstorage") };
        world.AddBlockEntity(pile);
        check(Fires() == 0, "an unlit ground pile (coal, firewood) is not a fire");
        typeof(BlockEntityGroundStorage).GetField("burning", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pile, true);
        check(Fires() == 1, "a burning ground pile is a fire");
    }

    static void RiftSampleBudget(Action<bool, string> check)
    {
        var core = new SeventhNightSystem();
        var env = new FakeEnvironment { Stability = (x, y, z) => 1.2 }; // stable: nothing leaks, only sampling is measured
        core.Environment = env;
        var pool = new ZombiePopulation(core);
        typeof(SeventhNightSystem).GetProperty("Population")!.SetValue(core, pool);
        var director = new LastWatchZones();
        typeof(LastWatchZones).GetField("core", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(director, core);
        var explored = Enumerable.Range(0, 1000).Select(i => new WatchZone(0, i % 40, i / 40)).ToArray();
        director.RunRiftLeak(explored, 110);
        check(env.StabilitySamples == LastWatchZones.RiftLeakSamplesPerSunset, "a sunset samples at most 256 new zones' stability");
        director.RunRiftLeak(explored, 110);
        check(env.StabilitySamples == 2 * LastWatchZones.RiftLeakSamplesPerSunset, "the next sunset samples the next 256, not the cached ones");
        director.RunRiftLeak(explored, 110); director.RunRiftLeak(explored, 110); director.RunRiftLeak(explored, 110);
        check(env.StabilitySamples == 1000, "every explored zone is sampled exactly once over several sunsets");

        env.Stability = (x, y, z) => .3;
        var core2 = new SeventhNightSystem { Environment = env };
        var pool2 = new ZombiePopulation(core2);
        typeof(SeventhNightSystem).GetProperty("Population")!.SetValue(core2, pool2);
        var d2 = new LastWatchZones();
        typeof(LastWatchZones).GetField("core", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(d2, core2);
        int added = d2.RunRiftLeak(new[] { new WatchZone(0, 0, 0) }, 110);
        check(added == 1, "a newly sampled unstable zone still leaks on the same sunset");
    }

    // 300 zones each holding a loaded 3x3 area with block entities: the whole
    // scan in one call (2.7) against one 8-zone slice per 200 ms tick (2.8).
    static void SlicedScan(Action<bool, string> check)
    {
        var world = new StabilityRegression.World();
        var director = StabilityRegression.Director(world, out _);
        var queue = new List<WatchZone>();
        for (int i = 0; i < 300; i++)
        {
            var zone = new WatchZone(0, i % 20, i / 20);
            queue.Add(zone);
            for (int x = 0; x < 3; x++) for (int z = 0; z < 3; z++)
            {
                int cx = zone.X * 3 + x, cz = zone.Z * 3 + z;
                world.LoadedColumns.Add((cx, cz));
                for (int k = 0; k < 4; k++) world.AddEntity(cx * 32 + 2 + k * 6, 61, cz * 32 + 5, "game:chest-east");
            }
            if (i % 3 == 0) world.AddHeat(zone.X * 96 + 40, 61, zone.Z * 96 + 40, "game:firepit-lit", 10f);
        }
        LastWatchZones.SunsetSnapshot Fresh() => new() { Today = 1, ScanQueue = queue.ToArray() };

        // Warm up (JIT) then measure.
        director.ScanSunset(Fresh(), int.MaxValue);
        var whole = Fresh();
        var sw = Stopwatch.StartNew();
        int all = director.ScanSunset(whole, int.MaxValue);
        double wholeMs = sw.Elapsed.TotalMilliseconds;

        var sliced = Fresh();
        int calls = 0;
        double worstMs = 0;
        int largest = 0;
        while (!sliced.ScanDone)
        {
            sw.Restart();
            int n = director.ScanSunset(sliced, new Config().MigrationScanZonesPerTick);
            worstMs = Math.Max(worstMs, sw.Elapsed.TotalMilliseconds);
            largest = Math.Max(largest, n);
            calls++;
        }
        check(all == 300 && whole.ScanDone, "2.7-style roll scans all 300 zones in one tick");
        check(largest == 8 && calls == 38, "2.8 scans at most 8 zones per tick (38 ticks for 300 zones)");
        check(sliced.Fires.Count == whole.Fires.Count && sliced.Fires.Count == 100 &&
              sliced.Fires.Keys.All(whole.Fires.ContainsKey), "sliced and single-tick scans find the same fires");
        Console.WriteLine($"  sunset scan, 300 zones: one tick {wholeMs:F1} ms (2.7) vs worst slice {worstMs:F2} ms over {calls} ticks x 200 ms (2.8)");

        // One zone that throws is skipped; the rest of the slice is scanned.
        world.AddHeat(queue[0].X * 96 + 50, 61, queue[0].Z * 96 + 50, "somemod:explodes", 5f, throws: true);
        var bad = Fresh();
        director.ScanSunset(bad, 8);
        check(bad.NextScan == 8, "a block entity that throws never stalls the slice");
    }

    static void Settings(Action<bool, string> check)
    {
        var c = new Config();
        check(c.ZonePlayerPresenceMaxBonus == .30 && c.ZoneSettlementFadeStartDays == 3 && c.ZoneSettlementFadeDays == 7 &&
              c.MigrationScanZonesPerTick == 8, "2.8 defaults");
        var hi = new Config { ZonePlayerPresenceMaxBonus = 50, ZoneSettlementFadeStartDays = 9999, ZoneSettlementFadeDays = 9999, MigrationScanZonesPerTick = 9999 };
        hi.Validate();
        check(hi.ZonePlayerPresenceMaxBonus == 5 && hi.ZoneSettlementFadeStartDays == 365 && hi.ZoneSettlementFadeDays == 365 &&
              hi.MigrationScanZonesPerTick == 100, "2.8 upper bounds");
        var lo = new Config { ZonePlayerPresenceMaxBonus = -1, ZoneSettlementFadeStartDays = -1, ZoneSettlementFadeDays = -1, MigrationScanZonesPerTick = 0 };
        lo.Validate();
        check(lo.ZonePlayerPresenceMaxBonus == 0 && lo.ZoneSettlementFadeStartDays == 0 && lo.ZoneSettlementFadeDays == 0 &&
              lo.MigrationScanZonesPerTick == 1, "2.8 lower bounds");
        check(StandaloneConfigStorage.FileFor(nameof(Config.ZonePlayerPresenceMaxBonus)) == StandaloneConfigStorage.AdvancedFile &&
              StandaloneConfigStorage.FileFor(nameof(Config.MigrationScanZonesPerTick)) == StandaloneConfigStorage.AdvancedFile &&
              StandaloneConfigStorage.FileFor(nameof(Config.ZoneSettlementFadeDays)) == StandaloneConfigStorage.AdvancedFile,
            "2.8 settings live in the advanced file");
        check(AdminConfiguration.Keys["presencecap"] == nameof(Config.ZonePlayerPresenceMaxBonus), "/zombieconfig presencecap");
    }
}
