using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

// In-memory reinforcement registry for tests (keyed by block coordinates).
public sealed class FakeReinforcement : IReinforcementAccess
{
    readonly Dictionary<(int, int, int), BlockReinforcement> data = new();
    public void Put(int x, int y, int z, int strength, string owner, int group, bool locked = false) =>
        data[(x, y, z)] = new BlockReinforcement { Strength = strength, PlayerUID = owner, LastPlayername = owner, GroupUid = group,
            Locked = locked, LockedByItemCode = locked ? "game:padlock-iron" : null };
    public bool Locked(int x, int y, int z) => data.TryGetValue((x, y, z), out var r) && r.Locked && r.LockedByItemCode != null;
    public void Consume(BlockPos p, int amount)
    {
        var r = data[(p.X, p.Y, p.Z)];
        r.Strength -= amount;
        if (r.Strength <= 0) data.Remove((p.X, p.Y, p.Z));
    }
    public int Strength(int x, int y, int z) => data.TryGetValue((x, y, z), out var r) ? r.Strength : 0;
    public string Owner(int x, int y, int z) => data.TryGetValue((x, y, z), out var r) ? r.PlayerUID : null;
    public int Group(int x, int y, int z) => data.TryGetValue((x, y, z), out var r) ? r.GroupUid : -1;
    public BlockReinforcement Get(BlockPos p) => data.TryGetValue((p.X, p.Y, p.Z), out var r) ? r : null;
    public void Clear(BlockPos p) => data.Remove((p.X, p.Y, p.Z));
    public bool IsReinforced(BlockPos p) => data.ContainsKey((p.X, p.Y, p.Z));
    public bool Strengthen(BlockPos p, IPlayer owner, int strength, int groupUid)
    {
        data[(p.X, p.Y, p.Z)] = new BlockReinforcement { Strength = strength, PlayerUID = owner.PlayerUID, LastPlayername = owner.PlayerName, GroupUid = groupUid };
        return true;
    }
}

// 2.1: horde light rules, dormant-first ordering, LastWatchSave v9 + noise,
// Alpha-led migration packs, bell readings and the new settings.
public static class EcologyRegression
{
    // Deterministic Random: scripted NextDouble / Next values, in order.
    sealed class SeqRandom : Random
    {
        readonly Queue<double> doubles; readonly Queue<int> ints;
        public SeqRandom(IEnumerable<double> d, IEnumerable<int> i) { doubles = new(d); ints = new(i); }
        public override double NextDouble() => doubles.Count > 0 ? doubles.Dequeue() : 0.999;
        public override int Next(int maxValue) => ints.Count > 0 ? Math.Min(ints.Dequeue(), maxValue - 1) : 0;
    }

    public static void Run(Action<bool, string> check)
    {
        HordeLight(check);
        DormantFirst(check);
        SaveV9AndNoise(check);
        AlphaPacks(check);
        Bells(check);
        NewSettings(check);
        WearHelper(check);
    }

    static void HordeLight(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        check(c.HordeSpawnIgnoreSunLight && !c.HordeSpawnIgnoreLightLevel, "horde sunlight is ignored by default");
        check(Rules.GetSpawnLightMode(false, c) == Rules.SpawnLightMode.SunAndBlockLight, "ambient/dormant placement checks sun + block light");
        check(Rules.GetSpawnLightMode(true, c) == Rules.SpawnLightMode.BlockLightOnly, "horde waves check block light only");
        int Twilight(bool blockOnly) => blockOnly ? 3 : 15;   // bright sky, no torches
        int Torchlit(bool blockOnly) => blockOnly ? 14 : 15;  // torch-lit at dusk
        check(Rules.SpawnLightAllows(Rules.GetSpawnLightMode(true, c), Twilight, c), "17:55 twilight does not block a horde wave");
        check(!Rules.SpawnLightAllows(Rules.GetSpawnLightMode(true, c), Torchlit, c), "torch light still protects against horde waves");
        check(!Rules.SpawnLightAllows(Rules.GetSpawnLightMode(false, c), Twilight, c), "twilight still blocks ambient spawns");
        c.HordeSpawnIgnoreSunLight = false;
        check(Rules.GetSpawnLightMode(true, c) == Rules.SpawnLightMode.SunAndBlockLight &&
              !Rules.SpawnLightAllows(Rules.GetSpawnLightMode(true, c), Twilight, c), "toggle off restores sun + block light for hordes");
        c.HordeSpawnIgnoreLightLevel = true;
        check(Rules.GetSpawnLightMode(true, c) == Rules.SpawnLightMode.Ignore && Rules.SpawnLightAllows(Rules.SpawnLightMode.Ignore, Torchlit, c),
              "HordeSpawnIgnoreLightLevel ignores all light");
    }

    static (LastWatchZones director, SeventhNightSystem core, ZombiePopulation pool) Director()
    {
        var core = new SeventhNightSystem();
        var pool = new ZombiePopulation(core);
        typeof(SeventhNightSystem).GetProperty("Population")!.SetValue(core, pool);
        var director = new LastWatchZones();
        typeof(LastWatchZones).GetField("core", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(director, core);
        return (director, core, pool);
    }

    static void DormantFirst(Action<bool, string> check)
    {
        var (director, core, pool) = Director();
        var zone = new WatchZone(0, 0, 0);
        var empty = new WatchZone(0, 4, 4);
        for (int i = 0; i < 6; i++) pool.AddPending(new Vec3d(10, 64, 10), 0, false);
        check(core.Settings.DormantWakeBeforeAmbient, "dormant-first is the default");
        check(director.AmbientSlotsRemaining(zone) == 5 && director.CanReactivateDormant(zone),
              "dormant-first: wakes allowed before the ambient quota is spent");
        check(director.AmbientWaitsForDormant(zone), "dormant-first: ambient spawning waits while dormant zombies are stored");
        check(!director.AmbientWaitsForDormant(empty) && director.CanAddAmbientPopulationSpawn(empty, "a"),
              "zones without dormant zombies spawn ambient normally");
        core.Settings.DormantReactivationPerZonePerDay = 2;
        director.RecordDormantReactivation(zone); director.RecordDormantReactivation(zone);
        check(!director.CanReactivateDormant(zone) && !director.AmbientWaitsForDormant(zone),
              "once the daily wake cap is hit, ambient spawning resumes");
        core.Settings.DormantReactivationPerZonePerDay = 0;
        core.Settings.DormantWakeBeforeAmbient = false;
        var fresh = new WatchZone(0, 0, 1);
        for (int i = 0; i < 3; i++) pool.AddPending(new Vec3d(10, 64, 100), 0, false);
        check(!director.CanReactivateDormant(fresh) && !director.AmbientWaitsForDormant(fresh),
              "ambient-first (toggle off): wakes wait for the ambient quota");
        for (int i = 0; i < 5; i++) director.RecordAmbientPopulationSpawn(fresh, "a");
        check(director.CanReactivateDormant(fresh), "ambient-first: spent quota unlocks wakes");
    }

    // Fake server for LastWatchZones Load/Save.
    sealed class SaveWorld
    {
        public readonly Dictionary<string, byte[]> Data = new();
        public double Day = 10.5;
        public int ShutdownCallbacks;
        public ICoreServerAPI Api;
        public SaveWorld()
        {
            var save = Fake.Make<ISaveGame>((m, a) =>
            {
                if (m.Name == "GetData") return Data.TryGetValue((string)a[0], out var v) ? v : null;
                if (m.Name == "StoreData") { Data[(string)a[0]] = (byte[])a[1]; return null; }
                return null;
            });
            var manager = Fake.Make<IWorldManagerAPI>((m, a) => m.Name == "get_SaveGame" ? save : null);
            var calendar = Fake.Make<IGameCalendar>((m, a) => m.Name == "get_TotalDays" ? Day : null);
            var world = Fake.Make<IServerWorldAccessor>((m, a) => m.Name == "get_Calendar" ? calendar : null);
            var events = Fake.Make<IServerEventAPI>((m, a) => { if (m.Name == "RegisterCallback") ShutdownCallbacks++; return null; });
            Api = Fake.Make<ICoreServerAPI>((m, a) => m.Name switch
            {
                "get_World" => world, "get_WorldManager" => manager, "get_Event" => events, _ => null
            });
        }
    }

    static (LastWatchZones director, Dictionary<WatchZone, WatchZoneState> zones) Loaded(SaveWorld world)
    {
        var (director, _, _) = Director();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(LastWatchZones).GetField("sapi", flags)!.SetValue(director, world.Api);
        typeof(LastWatchZones).GetMethod("Load", flags)!.Invoke(director, null);
        var zones = (Dictionary<WatchZone, WatchZoneState>)typeof(LastWatchZones).GetField("zones", flags)!.GetValue(director);
        return (director, zones);
    }

    static void SaveV9AndNoise(Action<bool, string> check)
    {
        const string key = "seventhnightzombies-lastwatch-zones-v1";
        var world = new SaveWorld();
        world.Data[key] = Encoding.UTF8.GetBytes(
            "{\"Version\":8,\"LastDailyRoll\":10,\"Zones\":[{\"Dimension\":0,\"X\":1,\"Z\":2,\"StonePaths\":3}]," +
            "\"ExploredZones\":[{\"Dimension\":0,\"X\":1,\"Z\":2}]}");
        var (director, zones) = Loaded(world);
        var zone = zones[new WatchZone(0, 1, 2)];
        check(zone.StonePaths == 3 && zone.NoiseScore == 0, "v8 save loads; NoiseScore defaults to 0");
        typeof(LastWatchZones).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(director, null);
        var saved = JObject.Parse(Encoding.UTF8.GetString(world.Data[key]));
        check((int)saved["Version"] == 12 && saved["ExploredZones"] == null && (string)saved["ExploredPacked"] != null && saved["Zones"]![0]!["NoiseScore"] == null && saved["Zones"]![0]!["SettlementIdleDays"] == null && saved["Pins"] == null, "saved as v12 with a packed zone list; zero noise, zero idle days and empty pins omitted");
        var c = director.GetType().GetField("core", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(director) as SeventhNightSystem;
        LastWatchZones.AddNoise(zone, 0.2, c!.Settings);
        typeof(LastWatchZones).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(director, null);
        Dictionary<WatchZone, WatchZoneState> reloaded = null;
        try { reloaded = Loaded(world).zones; } catch (TargetInvocationException) { }
        check(reloaded != null, "a v9 save written by this version loads again");
        check(reloaded != null && Math.Abs(reloaded[new WatchZone(0, 1, 2)].NoiseScore - 0.2) < 1e-9, "NoiseScore round-trips through a v9 save");
        // Noise-only zones are worth saving.
        check(LastWatchZones.HasZoneStateWorthSaving(new WatchZoneState { NoiseScore = 0.05 }), "a zone with only noise is kept");
        // Unknown future version: fail closed (exception + scheduled shutdown, no data replaced).
        var future = new SaveWorld();
        future.Data[key] = Encoding.UTF8.GetBytes("{\"Version\":13,\"Zones\":[]}");
        bool threw = false;
        try { Loaded(future); } catch (TargetInvocationException) { threw = true; }
        check(threw && future.ShutdownCallbacks == 1, "unknown save version fails closed and schedules shutdown");
        foreach (int v in new[] { 1, 5, 9, 11 })
        {
            var old = new SaveWorld();
            old.Data[key] = Encoding.UTF8.GetBytes("{\"Version\":" + v + ",\"LastDailyRoll\":9,\"Zones\":[]}");
            bool ok = true;
            try { Loaded(old); } catch { ok = false; }
            check(ok, $"save version {v} still loads");
        }

        // Noise accumulation and decay.
        var cfg = new Config(); cfg.Validate();
        var z = new WatchZoneState();
        for (int i = 0; i < 50; i++) LastWatchZones.AddNoise(z, LastWatchZones.NoisePerBlockPlaced, cfg);
        check(Math.Abs(z.NoiseScore - 0.1) < 1e-9, "50 placements add 0.1 noise");
        for (int i = 0; i < 100; i++) LastWatchZones.AddNoise(z, LastWatchZones.NoisePerBlockBroken, cfg);
        check(Math.Abs(z.NoiseScore - cfg.ZoneMaxNoiseScore) < 1e-9, "noise is clamped to ZoneMaxNoiseScore");
        LastWatchZones.DecayNoise(z, cfg);
        check(Math.Abs(z.NoiseScore - 0.175) < 1e-9, "sunset decay halves noise");
        z.NoiseScore = 0.015; LastWatchZones.DecayNoise(z, cfg);
        check(z.NoiseScore == 0, "noise below 0.01 after decay is zeroed");
        LastWatchZones.AddNoise(z, LastWatchZones.NoisePerBellRing, cfg);
        check(Math.Abs(z.NoiseScore - 0.08) < 1e-9, "a bell ring adds 0.08 noise");
        LastWatchZones.ResetDailyAllowances(z, 1);
        check(Math.Abs(z.NoiseScore - 0.08) < 1e-9, "daily allowance reset does not touch noise");
    }

    static void AlphaPacks(Action<bool, string> check)
    {
        var core = new SeventhNightSystem();
        var from = new WatchZone(0, 0, 0);
        var east = new WatchZone(0, 1, 0);
        var weighted = new[] { new KeyValuePair<WatchZone, double>(east, 1.0) };
        ZombiePopulation Pool(int alphas, int normalsSameChunk, int normalsOtherChunk)
        {
            var pool = new ZombiePopulation(core);
            for (int i = 0; i < alphas; i++) pool.AddPending(new Vec3d(5, 64, 5), 0, true);
            for (int i = 0; i < normalsSameChunk; i++) pool.AddPending(new Vec3d(5, 64, 5), 0, false);
            for (int i = 0; i < normalsOtherChunk; i++) pool.AddPending(new Vec3d(40, 100, 5), 0, false);
            return pool;
        }
        (long moved, List<MigrationTransfer> transfers, Dictionary<WatchZone, int> arrivals) Plan(ZombiePopulation pool, int pack, Random rand, int steps = 1)
        {
            var tx = new Dictionary<(string, int, int, bool), MigrationTransfer>();
            var arrivals = new Dictionary<WatchZone, int>();
            long moved = LastWatchZones.PlanZoneMigration(from, pool.MigrationSnapshot(), weighted, 1.0, 0.5, steps, pack, rand, tx, arrivals);
            return (moved, tx.Values.ToList(), arrivals);
        }
        // Alpha moves (roll 0.0, pick 0.3, chunk 4); every independent normal stays (0.9).
        var pool = Pool(1, 10, 0);
        var plan = Plan(pool, 5, new SeqRandom(new[] { 0.0, 0.3 }.Concat(Enumerable.Repeat(0.9, 10)), new[] { 4 }));
        var alphaMove = plan.transfers.FirstOrDefault(t => t.Alpha);
        var packMove = plan.transfers.FirstOrDefault(t => !t.Alpha);
        check(alphaMove != null && packMove != null && plan.moved == 6 && packMove.Count == 5 && packMove.DestX == alphaMove.DestX && packMove.DestZ == alphaMove.DestZ,
              "a migrating Alpha leads five normals to the same landing chunk");
        check(plan.arrivals[east] == 6, "pack arrivals counted in the destination zone");
        check(pool.ApplyMigration(plan.transfers) && pool.CountStored() == 11 && pool.DormantCount == 11 &&
              pool.DormantInZone(east) == 6 && pool.DormantInZone(from) == 5, "pack migration conserves the population");
        // Remaining normals still roll independently (all move: roll 0.0 each).
        pool = Pool(1, 10, 0);
        var seq = new List<double> { 0.0, 0.3 };
        for (int i = 0; i < 5; i++) { seq.Add(0.0); seq.Add(0.3); }
        plan = Plan(pool, 5, new SeqRandom(seq, Enumerable.Repeat(0, 10)));
        check(plan.moved == 11 && pool.ApplyMigration(plan.transfers) && pool.CountStored() == 11, "leftover normals roll on their own");
        // Pack disabled.
        pool = Pool(1, 10, 0);
        plan = Plan(pool, 0, new SeqRandom(new[] { 0.0, 0.3 }.Concat(Enumerable.Repeat(0.9, 10)), new[] { 0 }));
        check(plan.moved == 1 && plan.transfers.Count == 1 && plan.transfers[0].Alpha, "AlphaMigrationPackSize 0 moves the Alpha alone");
        // Pack bigger than the zone's normals; normals in another chunk of the same zone.
        pool = Pool(1, 0, 3);
        plan = Plan(pool, 20, new SeqRandom(new[] { 0.0, 0.3 }, new[] { 2 }));
        var pulled = plan.transfers.FirstOrDefault(t => !t.Alpha);
        var otherChunk = pool.MigrationSnapshot().Single(c2 => c2.Normal > 0);
        check(pulled != null && plan.moved == 4 && pulled.Count == 3 && pulled.Source == otherChunk.Key && pulled.DestY == otherChunk.Y,
              "pack pulls normals from another chunk of the zone, keeping their height band");
        check(pool.ApplyMigration(plan.transfers) && pool.CountStored() == 4 && pool.DormantInZone(east) == 4, "cross-chunk pack conserves");
        // Alpha stays: no pack moves; horde double step.
        pool = Pool(1, 4, 0);
        plan = Plan(pool, 5, new SeqRandom(Enumerable.Repeat(0.9, 5), Array.Empty<int>()));
        check(plan.moved == 0 && plan.transfers.Count == 0, "an Alpha that stays keeps its pack home");
        pool = Pool(1, 2, 0);
        plan = Plan(pool, 5, new SeqRandom(new[] { 0.0, 0.3 }, new[] { 0 }), steps: 2);
        check(plan.arrivals.ContainsKey(new WatchZone(0, 1, 0)) && plan.moved == 3,
              "pack follows the Alpha's step (destination never overshoots the goal)");
    }

    static void Bells(Action<bool, string> check)
    {
        var none = new Dictionary<(int, int), long>();
        string quiet = BellReport.Describe(0, none, 30);
        check(quiet.Contains("quiet"), "empty area reads as quiet");
        check(BellReport.Describe(3, none, 30).Contains("restless"), "a few dormant read as restless");
        check(BellReport.Describe(12, none, 30).Contains("gathering"), "many dormant read as gathering");
        check(BellReport.Describe(30, none, 30).Contains("overrun"), "threshold reads as overrun");
        var near = new Dictionary<(int, int), long> { [(1, -1)] = 12, [(0, 1)] = 2 };
        string report = BellReport.Describe(0, near, 30);
        check(report.Contains("north-east") && report.Contains("gathering"), "heaviest adjacent zone gives direction and level");
        check(!report.Any(char.IsDigit) && !BellReport.Describe(500, near, 30).Any(char.IsDigit), "bell readings never show raw numbers");
        check(BellReport.Direction(0, -1) == "north" && BellReport.Direction(-1, 1) == "south-west", "compass directions (north = -Z)");
        var (director, _, pool) = Director();
        for (int i = 0; i < 40; i++) pool.AddPending(new Vec3d(10, 64, 10), 0, false);
        for (int i = 0; i < 4; i++) pool.AddPending(new Vec3d(10, 64, -50), 0, false);
        string reading = director.BellReading(new BlockPos(20, 70, 20, 0));
        check(reading.Contains("overrun") && reading.Contains("north"), "bell reads own and adjacent zones from the dormant pool");
        check(pool.DormantInZone(new WatchZone(0, 0, 0)) == 40 && pool.DormantInZone(new WatchZone(0, 0, -1)) == 4, "per-zone dormant counts");
    }

    static void NewSettings(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        check(c.InfectionPauseWhileOffline && c.HordeSpawnIgnoreSunLight && c.DormantWakeBeforeAmbient &&
              c.ScreamerWindupSeconds == 2 && c.BloaterReinforcementDamage == 30 && c.BloaterReinforcementRadius == 3 &&
              c.ZoneMaxNoiseScore == 0.35 && c.ZoneNoiseDecayMultiplier == 0.5 && c.AlphaMigrationPackSize == 5, "2.1 defaults");
        var clamp = new Config { ScreamerWindupSeconds = 99, BloaterReinforcementDamage = 999, BloaterReinforcementRadius = 50,
            ZoneMaxNoiseScore = 5, ZoneNoiseDecayMultiplier = -1, AlphaMigrationPackSize = 99 };
        clamp.Validate();
        check(clamp.ScreamerWindupSeconds == 10 && clamp.BloaterReinforcementDamage == 300 && clamp.BloaterReinforcementRadius == 8 &&
              clamp.ZoneMaxNoiseScore == 1 && clamp.ZoneNoiseDecayMultiplier == 0 && clamp.AlphaMigrationPackSize == 20, "2.1 ranges clamp");
        foreach (var name in new[] { nameof(Config.InfectionPauseWhileOffline), nameof(Config.HordeSpawnIgnoreSunLight),
                     nameof(Config.DormantWakeBeforeAmbient), nameof(Config.BloaterReinforcementDamage) })
            check(StandaloneConfigStorage.FileFor(name) == StandaloneConfigStorage.MainFile, "main config: " + name);
        foreach (var name in new[] { nameof(Config.ScreamerWindupSeconds), nameof(Config.BloaterReinforcementRadius),
                     nameof(Config.ZoneMaxNoiseScore), nameof(Config.ZoneNoiseDecayMultiplier), nameof(Config.AlphaMigrationPackSize) })
            check(StandaloneConfigStorage.FileFor(name) == StandaloneConfigStorage.AdvancedFile, "advanced config: " + name);
        check(AdminConfiguration.Keys["infectionpauseoffline"] == nameof(Config.InfectionPauseWhileOffline) &&
              AdminConfiguration.Keys["hordeignoresunlight"] == nameof(Config.HordeSpawnIgnoreSunLight) &&
              AdminConfiguration.Keys["dormantfirst"] == nameof(Config.DormantWakeBeforeAmbient) &&
              AdminConfiguration.Keys["bloaterreinforcementdamage"] == nameof(Config.BloaterReinforcementDamage), "2.1 /zombieconfig names");
    }

    static void WearHelper(Action<bool, string> check)
    {
        var store = new FakeReinforcement();
        var pos = new BlockPos(0, 0, 0, 0);
        check(ReinforcementWear.Wear(store, pos, 5) == ReinforcementWear.Result.NotReinforced, "unreinforced block reported as such");
        store.Put(0, 0, 0, 3, "x", 0);
        check(ReinforcementWear.Wear(store, pos, 5) == ReinforcementWear.Result.Cleared && !store.IsReinforced(pos),
              "damage at or above strength clears without needing the owner");
        store.Put(0, 0, 0, 30, "offline-owner", 4, locked: true);
        check(ReinforcementWear.Wear(store, pos, 5) == ReinforcementWear.Result.Reduced && store.Strength(0, 0, 0) == 25 &&
              store.Owner(0, 0, 0) == "offline-owner" && store.Group(0, 0, 0) == 4,
              "2.2.1: partial wear keeps the owner and group in place, even for an owner who never logs in");
        check(store.Locked(0, 0, 0), "2.2.1: partial wear keeps the padlock");
    }
}
