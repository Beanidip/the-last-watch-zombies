using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

// 2.2.1 release blockers (docs/REVIEW_2026-12.md §9): shutdown saves, config
// failures, multiblock sieges, door locks, bonfire drops, instability
// calibration, Zombieween vs the storage cap, death names and quiet bandage.
public static class ReleaseBlockerRegression
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Run(Action<bool, string> check)
    {
        ShutdownSave(check);
        ConfigFailures(check);
        InstabilityMigration(check);
        ZombieFallback(check);
        Doors(check);
        Multiblock(check);
        BonfireDrops(check);
        Instability(check);
        RiftLeakCap(check);
        EventSeededCap(check);
        QuietBandage(check);
    }

    // Minimal server: a save game that stores and returns data, a logger that
    // records errors, and event/world stubs.
    sealed class Server
    {
        public readonly Dictionary<string, byte[]> Data = new();
        public readonly List<string> Errors = new();
        public readonly Dictionary<string, Func<JObject>> Configs = new();
        public readonly Dictionary<string, JObject> Stored = new();
        public ICoreServerAPI Api;
        public Server()
        {
            var save = Fake.Make<ISaveGame>((m, a) =>
            {
                if (m.Name == "GetData") return Data.TryGetValue((string)a[0], out var v) ? v : null;
                if (m.Name == "StoreData") { Data[(string)a[0]] = (byte[])a[1]; return null; }
                return null;
            });
            var manager = Fake.Make<IWorldManagerAPI>((m, a) => m.Name == "get_SaveGame" ? save : null);
            var logger = Fake.Make<ILogger>((m, a) =>
            {
                if (m.Name == "Error") Errors.Add(string.Format((string)a[0], a.Length > 1 ? (object[])a[1] : Array.Empty<object>()));
                return null;
            });
            var events = Fake.Make<IServerEventAPI>((m, a) => null);
            var world = Fake.Make<IServerWorldAccessor>((m, a) => null);
            Api = Fake.Make<ICoreServerAPI>((m, a) => m.Name switch
            {
                "get_World" => world, "get_WorldManager" => manager, "get_Event" => events, "get_Logger" => logger,
                "LoadModConfig" => Configs.TryGetValue((string)a[0], out var f) ? f() : null,
                "StoreModConfig" => Store(a),
                "get_Side" => EnumAppSide.Server,
                _ => null
            });
        }
        object Store(object[] a) { Stored[(string)a[1]] = (JObject)a[0]; return null; }
    }

    static void Set(object o, string name, object value)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType)
        {
            var f = t.GetField(name, Any);
            if (f != null) { f.SetValue(o, value); return; }
            var p = t.GetProperty(name, Any);
            if (p != null) { p.SetValue(o, value); return; }
        }
        throw new Exception("missing member " + name);
    }
    static object Get(object o, string name)
    {
        for (var t = o.GetType(); t != null; t = t.BaseType)
        {
            var p = t.GetProperty(name, Any);
            if (p != null) return p.GetValue(o);
            var f = t.GetField(name, Any);
            if (f != null) return f.GetValue(o);
        }
        throw new Exception("missing member " + name);
    }
    static object Call(object o, string name, params object[] args) =>
        o.GetType().GetMethod(name, Any)!.Invoke(o, args);

    static void ShutdownSave(Action<bool, string> check)
    {
        // Dormant pool: the engine disposes mods BEFORE its final save, so
        // Dispose itself must store the data.
        var server = new Server();
        var core = new SeventhNightSystem { Server = server.Api };
        var pool = new ZombiePopulation(core);
        Set(core, "Population", pool);
        pool.AddPending(new Vec3d(10, 64, 10), 0, false);
        core.Dispose();
        check(!server.Data.ContainsKey("seventhnightzombies-dormant-population-v1"),
              "shutdown: a population that never loaded is not saved (fail-closed load kept)");
        Set(core, "populationLoaded", true);
        core.Dispose();
        var saved = server.Data.TryGetValue("seventhnightzombies-dormant-population-v1", out var bytes)
            ? JsonConvert.DeserializeObject<PopulationSnapshot>(Encoding.UTF8.GetString(bytes)) : null;
        check(saved != null && saved.Chunks.Sum(c => c.Normal + c.Alpha) == 1,
              "shutdown: Dispose stores the dormant pool before the engine's final save");
        check(server.Data.ContainsKey("thelastwatch-stake-timers"),
              "shutdown: Dispose stores stake timers too");

        // Zone records.
        var zoneServer = new Server();
        var zcore = new SeventhNightSystem();
        Set(zcore, "Population", new ZombiePopulation(zcore));
        var director = new LastWatchZones();
        Set(director, "core", zcore);
        Set(director, "sapi", zoneServer.Api);
        director.Dispose();
        check(zoneServer.Data.Count == 0, "shutdown: zones that never loaded are not saved");
        Set(director, "zonesLoaded", true);
        director.Dispose();
        check(zoneServer.Data.ContainsKey("seventhnightzombies-lastwatch-zones-v1"),
              "shutdown: Dispose stores the zone records before the engine's final save");
    }

    static void ConfigFailures(Action<bool, string> check)
    {
        var server = new Server();
        server.Configs[StandaloneConfigStorage.AdvancedFile] = () => new JObject { ["AttackDamage"] = 7 };
        server.Configs[StandaloneConfigStorage.MainFile] = () => throw new JsonReaderException("Unexpected character ',' at line 3");
        var settings = StandaloneConfigStorage.Load(server.Api, out var failed);
        check(failed.SequenceEqual(new[] { StandaloneConfigStorage.MainFile }) && settings.AttackDamage == 7 &&
              settings.MaxActiveZombies == new Config().MaxActiveZombies,
              "config: malformed main file is skipped (defaults), readable advanced file still applies");
        check(server.Errors.Any(e => e.Contains(StandaloneConfigStorage.MainFile)), "config: the unreadable file is named in the log");

        server.Configs[StandaloneConfigStorage.MainFile] = () => new JObject { ["MaxActiveZombies"] = "lots", ["BlockBreakingEnabled"] = false };
        settings = StandaloneConfigStorage.Load(server.Api, out failed);
        check(failed.Count == 1 && settings.BlockBreakingEnabled,
              "config: a value of the wrong type rejects that whole file instead of half-applying it");

        server.Configs[StandaloneConfigStorage.MainFile] = () => new JObject { ["MaxActiveZombies"] = 99 };
        settings = StandaloneConfigStorage.Load(server.Api, out failed);
        check(failed.Count == 0 && settings.MaxActiveZombies == 99, "config: valid files load normally");
    }

    static void InstabilityMigration(Action<bool, string> check)
    {
        var old = new JObject { ["UnstableZoneStabilityThreshold"] = 0.85, ["UnstableZoneRiftLeakThreshold"] = 0.7 };
        var s = new Config(); JsonConvert.PopulateObject(old.ToString(), s);
        StandaloneConfigStorage.MigrateInstabilityDefaults(s, old);
        check(s.UnstableZoneStabilityThreshold == 1.0 && s.UnstableZoneRiftLeakThreshold == 0.9,
              "config: untouched 2.2.0 instability defaults move to the 2.2.1 defaults");
        var custom = new JObject { ["UnstableZoneStabilityThreshold"] = 0.6, ["UnstableZoneRiftLeakThreshold"] = 0.7 };
        s = new Config(); JsonConvert.PopulateObject(custom.ToString(), s);
        StandaloneConfigStorage.MigrateInstabilityDefaults(s, custom);
        check(s.UnstableZoneStabilityThreshold == 0.6 && s.UnstableZoneRiftLeakThreshold == 0.9,
              "config: an admin-chosen threshold is kept");
        var current = new JObject { ["UnstableZoneStabilityThreshold"] = 0.85, ["UnstableZoneStabilityFloor"] = 0.8 };
        s = new Config(); JsonConvert.PopulateObject(current.ToString(), s);
        StandaloneConfigStorage.MigrateInstabilityDefaults(s, current);
        check(s.UnstableZoneStabilityThreshold == 0.85, "config: files written by 2.2.1 are never migrated again");
    }

    static void ZombieFallback(Action<bool, string> check)
    {
        var zombie = new Zombie();
        var c = (Config)Get(zombie, "C");
        check(c != null && c.BlockBreakIntervalSeconds > 0,
              "zombie: settings fall back to defaults when the mod system is missing (entity load never throws)");
    }

    static void Doors(Action<bool, string> check)
    {
        check(!Zombie.DoorLockedAgainstZombies(null, true, false, null), "doors: a plain door can be opened by a horde");
        check(!Zombie.DoorLockedAgainstZombies(null, true, false, new BlockReinforcement { Strength = 5 }),
              "doors: reinforcement alone does not lock a door");
        check(Zombie.DoorLockedAgainstZombies(null, true, false, new BlockReinforcement { Strength = 5, Locked = true }),
              "doors: padlocked doors stay shut");
        check(Zombie.DoorLockedAgainstZombies("tobias", true, false, null), "doors: story-locked doors stay shut");
        check(Zombie.DoorLockedAgainstZombies(null, true, true, null), "doors: barred doors stay shut");
        check(Zombie.DoorLockedAgainstZombies(null, false, false, null), "doors: doors that cannot be opened by hand stay shut");
    }

    static void Multiblock(Action<bool, string> check)
    {
        var claims = Fake.Make<ILandClaimAPI>((m, a) => Array.Empty<LandClaim>());
        var blocks = Fake.Make<IBlockAccessor>((m, a) => null);
        var world = Fake.Make<IServerWorldAccessor>((m, a) => m.Name switch
        {
            "get_Claims" => claims, "get_BlockAccessor" => blocks, _ => null
        });
        var core = new SeventhNightSystem();
        var zombie = new Zombie { World = world };
        Set(zombie, "system", core);
        var pos = new BlockPos(0, 64, 0, 0);
        check((bool)Call(zombie, "IsSafeToSiege", pos, new Block { Code = new AssetLocation("game:planks-oak-ud") }),
              "siege: an ordinary wall block can be sieged (control)");
        check(!(bool)Call(zombie, "IsSafeToSiege", pos, new BlockMultiblock { Code = new AssetLocation("game:multiblock-monolithic-1-0-0") }),
              "siege: multiblock parts (gate halves, trunk halves) are never sieged");
    }

    static void BonfireDrops(Action<bool, string> check)
    {
        var starter = new Block { Code = new AssetLocation(LastWatchZones.BonfireCode) };
        var firewood = new Item { Code = new AssetLocation("game:firewood") };
        string Show(ItemStack[] d) => string.Join(",", d.Select(s => s.Collectible.Code.Path + "x" + s.StackSize));
        check(Show(BlockPitBonfire.DropsFor(starter, firewood, burning: true, kindling: 4)) == "pitbonfirex1",
              "bonfire: a burning bonfire drops only the unlit starter (no permanent light item)");
        check(Show(BlockPitBonfire.DropsFor(starter, firewood, burning: false, kindling: 4)) == "pitbonfirex1,firewoodx4",
              "bonfire: a loaded bonfire returns the starter and its four firewood");
        check(Show(BlockPitBonfire.DropsFor(starter, firewood, burning: false, kindling: 0)) == "pitbonfirex1",
              "bonfire: an empty starter drops itself");
    }

    static void Instability(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        check(c.UnstableZoneStabilityThreshold == 1.0 && c.UnstableZoneStabilityFloor == 0.8 && c.UnstableZoneRiftLeakThreshold == 0.9,
              "instability: 2.2.1 defaults follow vanilla's surface range (0.8 to 1.5)");
        check(Rules.UnstableVariantMultiplier(1.2, c) == 1 && Rules.UnstableVariantMultiplier(1.0, c) == 1,
              "instability: stable ground (1.0 and above) has no effect");
        check(Math.Abs(Rules.UnstableVariantMultiplier(0.9, c) - 1.75) < 1e-9,
              "instability: halfway between floor and threshold gives half the boost");
        check(Rules.UnstableVariantMultiplier(0.8, c) == 2.5,
              "instability: vanilla's lowest surface stability (0.8) reaches the full multiplier");
        check(Rules.UnstableVariantMultiplier(0.3, c) == 2.5, "instability: storm-lowered stability is capped at the full multiplier");
        var legacy = new Config { UnstableZoneStabilityThreshold = 0.5, UnstableZoneStabilityFloor = 0.8 }; legacy.Validate();
        check(legacy.UnstableZoneStabilityFloor == 0 && Math.Abs(Rules.UnstableVariantMultiplier(0.25, legacy) - 1.75) < 1e-9,
              "instability: a floor at or above the threshold falls back to measuring from 0");
    }

    static void RiftLeakCap(Action<bool, string> check)
    {
        var env = new FakeEnvironment { Stability = (x, y, z) => 0.8 }; // real vanilla surface floor
        var core = new SeventhNightSystem { Environment = env };
        var pool = new ZombiePopulation(core);
        Set(core, "Population", pool);
        var director = new LastWatchZones();
        Set(director, "core", core);
        var zones = Enumerable.Range(0, 40).Select(i => new WatchZone(0, i * 3, 0)).ToList();
        int added = director.RunRiftLeak(zones, 110);
        check(added == 20 && pool.DormantCount == 20,
              "rift leak: fires on real surface stability (0.8) and stops at 20 per sunset");
        core.Settings.UnstableZoneRiftLeakPerSunsetCap = 0;
        check(director.RunRiftLeak(zones, 110) == 0, "rift leak: per-sunset cap 0 disables it");
        env.Stability = (x, y, z) => 0.95;
        var fresh = new LastWatchZones(); Set(fresh, "core", core);
        core.Settings.UnstableZoneRiftLeakPerSunsetCap = 20;
        check(fresh.RunRiftLeak(zones.Select(z => new WatchZone(0, z.X, 9)), 110) == 0,
              "rift leak: ground at or above the 0.9 threshold never leaks");
    }

    static void EventSeededCap(Action<bool, string> check)
    {
        var server = new Server();
        var core = new SeventhNightSystem { Server = server.Api };
        core.Settings.DormantPopulationCap = 10;
        var pool = new ZombiePopulation(core);
        Set(core, "Population", pool);
        pool.AddEventDormant(new WatchZone(0, 0, 0), 50, 110);
        for (int i = 0; i < 12; i++) pool.AddPending(new Vec3d(500, 64, 500), 0, false);
        check(pool.DormantCount == 60 && pool.EventSeededCount == 50 && pool.NaturalDormantCount == 10,
              "zombieween: event zombies sit outside the cap; natural storage still fills to its own cap");
        pool.Save();
        var reloaded = new ZombiePopulation(core);
        reloaded.Load();
        check(reloaded.DormantCount == 60 && reloaded.EventSeededCount == 50, "zombieween: the event share survives save and load");

        // A pre-2.2.1 save has no EventSeeded field: excess over the cap is
        // treated as event-seeded, which re-opens natural storage.
        var legacy = new PopulationSnapshot { Chunks = { new DormantChunk { X = 1, Y = 3, Z = 1, Normal = 300 } } };
        server.Data["seventhnightzombies-dormant-population-v1"] = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(legacy));
        core.Settings.DormantPopulationCap = 250;
        var old = new ZombiePopulation(core); old.Load();
        check(old.EventSeededCount == 50 && old.NaturalDormantCount == 250,
              "zombieween: an old over-cap save counts the excess as event-seeded");
        var bad = new PopulationSnapshot { EventSeeded = -1, Chunks = { new DormantChunk { X = 1, Y = 3, Z = 1, Normal = 3 } } };
        server.Data["seventhnightzombies-dormant-population-v1"] = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(bad));
        bool threw = false;
        try { new ZombiePopulation(core).Load(); } catch (InvalidDataException) { threw = true; }
        check(threw, "zombieween: a negative event count is treated as a corrupt save (fail closed)");
    }

    static void QuietBandage(Action<bool, string> check)
    {
        var player = new EntityPlayer();
        player.WatchedAttributes.SetBool(SeventhNightSystem.QuietBandageKey, true);
        var allow = typeof(CompatibilityHooks).GetMethod("AllowPlayerSound", Any)!;
        bool Allowed(string type) => (bool)allow.Invoke(null, new object[] { player, type })!;
        check(!Allowed("smallhurt") && !Allowed("hurt"), "eye bandage: mutes both the small and the normal hurt sound");
        check(Allowed("eat"), "eye bandage: other player sounds still play");
    }
}
