using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

// 2.5 admin zone pins: overlap rules, falloff, Safe blocking, migration,
// Epicenter feed, save v10, and /zombiepin.
public static class ZonePinRegression
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static ZonePinRecord Pin(string name, ZonePinType t, int x, int z, int radius, int dim = 0) =>
        ZonePins.Create(name, t, new WatchZone(dim, x, z), radius);
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

    sealed class SaveWorld
    {
        public readonly Dictionary<string, byte[]> Data = new();
        public int Callbacks;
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
            var calendar = Fake.Make<IGameCalendar>((m, a) => m.Name == "get_TotalDays" ? 10.5 : null);
            var world = Fake.Make<IServerWorldAccessor>((m, a) => m.Name == "get_Calendar" ? calendar : null);
            var events = Fake.Make<IServerEventAPI>((m, a) => { if (m.Name == "RegisterCallback") Callbacks++; return null; });
            Api = Fake.Make<ICoreServerAPI>((m, a) => m.Name switch
            { "get_World" => world, "get_WorldManager" => manager, "get_Event" => events, _ => null });
        }
    }

    static (LastWatchZones director, SeventhNightSystem core, ZombiePopulation pool) Director(SaveWorld world = null)
    {
        var core = new SeventhNightSystem();
        var pool = new ZombiePopulation(core);
        typeof(SeventhNightSystem).GetProperty("Population")!.SetValue(core, pool);
        var director = new LastWatchZones();
        typeof(LastWatchZones).GetField("core", Hidden)!.SetValue(director, core);
        if (world != null)
        {
            typeof(LastWatchZones).GetField("sapi", Hidden)!.SetValue(director, world.Api);
            typeof(LastWatchZones).GetMethod("Load", Hidden)!.Invoke(director, null);
        }
        else typeof(LastWatchZones).GetField("zonesLoaded", Hidden)!.SetValue(director, true);
        return (director, core, pool);
    }

    public static void Run(Action<bool, string> check)
    {
        Rules(check);
        Gates(check);
        Migration(check);
        Feed(check);
        Persistence(check);
        Commands(check);
    }

    static void Rules(Action<bool, string> check)
    {
        var threat = Pin("t", ZonePinType.Threat, 0, 0, 2);
        var at2 = ZonePins.Evaluate(new WatchZone(0, 2, -2), new[] { threat });
        var at3 = ZonePins.Evaluate(new WatchZone(0, 3, 0), new[] { threat });
        check(at2.Any && Near(at2.SpawnMultiplier, 1.5) && Near(at2.VariantMultiplier, 1.5) && Near(at2.AlphaChance, 0.02),
              "pin: Threat applies flat values out to d == radius (Chebyshev corner)");
        check(!at3.Any && at3.SpawnMultiplier == 1 && at3.VariantMultiplier == 1, "pin: d == radius + 1 is outside");
        check(!ZonePins.Evaluate(new WatchZone(1, 0, 0), new[] { threat }).Any, "pin: other dimensions are unaffected");

        var epi = Pin("e", ZonePinType.Epicenter, 0, 0, 3);
        var e0 = ZonePins.Evaluate(new WatchZone(0, 0, 0), new[] { epi });
        var e3 = ZonePins.Evaluate(new WatchZone(0, 0, 3), new[] { epi });
        check(Near(e0.VariantMultiplier, 2.5) && Near(e0.SpawnMultiplier, 2.0) && Near(e0.AlphaChance, 0.05),
              "pin: Epicenter is full strength at its centre");
        check(Near(e3.VariantMultiplier, 1 + 1.5 * 0.25) && Near(e3.SpawnMultiplier, 1 + 1.0 * 0.25) && Near(e3.AlphaChance, 0.05 * 0.25),
              "pin: Epicenter falls off linearly to 1/(radius+1) at its edge");
        var e0r = Pin("e0", ZonePinType.Epicenter, 0, 0, 0);
        check(Near(ZonePins.Evaluate(new WatchZone(0, 0, 0), new[] { e0r }).VariantMultiplier, 2.5), "pin: radius-0 Epicenter has no falloff");

        var strong = Pin("s", ZonePinType.Threat, 0, 0, 2); strong.SpawnMultiplier = 3; strong.Strength = 1.2;
        var both = ZonePins.Evaluate(new WatchZone(0, 0, 0), new[] { strong, epi });
        check(Near(both.SpawnMultiplier, 3) && Near(both.VariantMultiplier, 2.5) && Near(both.AlphaChance, 0.05) && both.PinNames.Count == 2,
              "pin: overlapping threats take the maximum of each value, never the product");

        var safe = Pin("home", ZonePinType.Safe, 0, 0, 1);
        var safeHere = ZonePins.Evaluate(new WatchZone(0, 1, 1), new[] { strong, safe, epi });
        check(safeHere.IsSafe && safeHere.SpawnMultiplier == 0 && safeHere.VariantMultiplier == 1 && safeHere.AlphaChance == 0 && safeHere.BlocksMigration,
              "pin: Safe overrides Threat and Epicenter");
        safe.BlockMigration = false;
        check(ZonePins.Evaluate(new WatchZone(0, 0, 0), new[] { safe }).IsSafe && !ZonePins.Evaluate(new WatchZone(0, 0, 0), new[] { safe }).BlocksMigration,
              "pin: a Safe pin with blockmigration off still blocks spawns but not migration");

        check(ZonePins.ScaledAmbientLimit(5, both) == 15 && ZonePins.ScaledAmbientLimit(5, at2) == 8,
              "pin: ambient quota scales, halves round up (5 x 1.5 = 8)");
        check(ZonePins.ScaledAmbientLimit(0, both) == 0 && ZonePins.ScaledAmbientLimit(5, safeHere) == 0,
              "pin: a zero base quota stays zero; Safe quota is zero");
        var zero = Pin("z", ZonePinType.Threat, 0, 0, 0); zero.SpawnMultiplier = 0;
        var zeroFx = ZonePins.Evaluate(new WatchZone(0, 0, 0), new[] { zero });
        check(ZonePins.ScaledWakeBatch(3, 10, zeroFx) == 1 && ZonePins.ScaledWakeBatch(3, 4, both) == 4 && ZonePins.ScaledWakeBatch(3, 10, at2) == 5,
              "pin: wake batch scales, at least 1 and capped by the per-pass total");
    }

    static void Gates(Action<bool, string> check)
    {
        var (director, core, pool) = Director();
        var safeZone = new WatchZone(0, 0, 0);
        var threatZone = new WatchZone(0, 10, 0);
        for (int i = 0; i < 4; i++) pool.AddPending(new Vec3d(10, 64, 10), 0, false);
        check(director.CanReactivateDormant(safeZone) && director.CanAddAmbientPopulationSpawn(safeZone, "p"),
              "pin gates: baseline zone spawns and wakes");
        director.AddPin(Pin("home", ZonePinType.Safe, 0, 0, 1));
        check(!director.CanReactivateDormant(safeZone) && !director.CanAddAmbientPopulationSpawn(safeZone, "p") &&
              director.AmbientSlotsRemaining(safeZone) == 0 && !director.AmbientWaitsForDormant(safeZone),
              "Safe pin blocks ambient spawns and dormant wakes");
        check(pool.DormantInZone(safeZone) == 4, "Safe pin keeps stored zombies stored (none lost)");
        check(director.CanReactivateDormant(new WatchZone(0, 2, 0)), "outside the Safe radius wakes normally");
        director.AddPin(Pin("hot", ZonePinType.Threat, 10, 0, 0));
        check(director.AmbientSlotsRemaining(threatZone) == 8, "Threat pin raises the ambient quota (5 -> 8)");
        for (int i = 0; i < 7; i++) director.RecordAmbientPopulationSpawn(threatZone, "p");
        check(director.CanAddAmbientPopulationSpawn(threatZone, "p"), "Threat zone still has slots past the base 5");
        director.RecordAmbientPopulationSpawn(threatZone, "p");
        check(!director.CanAddAmbientPopulationSpawn(threatZone, "p"), "Threat zone stops at its scaled quota");
        director.RemovePin("home");
        check(director.CanReactivateDormant(safeZone), "removing the Safe pin lets stored zombies wake again");

        // Rift leak skips Safe zones (owner choice 2A).
        var env = new FakeEnvironment { Stability = (x, y, z) => 0.5 };
        core.Environment = env;
        director.AddPin(Pin("calm", ZonePinType.Safe, 30, 0, 0));
        int leaked = director.RunRiftLeak(new[] { new WatchZone(0, 30, 0), new WatchZone(0, 33, 0) }, 110);
        check(leaked == 1 && pool.DormantInZone(new WatchZone(0, 30, 0)) == 0 && pool.DormantInZone(new WatchZone(0, 33, 0)) == 1,
              "rift leak skips Safe-pinned zones");
    }

    static void Migration(Action<bool, string> check)
    {
        var from = new WatchZone(0, 0, 0);
        System.Func<WatchZone, bool> strip = z => z.X == 1;
        check(ZonePins.ClipMigration(from, new WatchZone(0, 2, 0), strip) == null,
              "migration: a two-zone move whose first step is Safe stays put");
        System.Func<WatchZone, bool> far = z => z.X == 2;
        check(ZonePins.ClipMigration(from, new WatchZone(0, 2, 0), far) == new WatchZone(0, 1, 0),
              "migration: a two-zone move stops at the border before the Safe zone");
        check(ZonePins.ClipMigration(from, new WatchZone(0, 2, 0), null) == new WatchZone(0, 2, 0), "migration: no pins, no change");

        var core = new SeventhNightSystem();
        var east = new WatchZone(0, 1, 0);
        var weighted = new[] { new KeyValuePair<WatchZone, double>(east, 1.0) };
        ZombiePopulation Pool()
        {
            var pool = new ZombiePopulation(core);
            for (int i = 0; i < 10; i++) pool.AddPending(new Vec3d(5, 64, 5), 0, false);
            return pool;
        }
        var tx = new Dictionary<(string, int, int, bool), MigrationTransfer>();
        var arrivals = new Dictionary<WatchZone, int>();
        var blockedPool = Pool();
        long moved = LastWatchZones.PlanZoneMigration(from, blockedPool.MigrationSnapshot(), weighted, 1.0, 1.0, 1, 0,
            new Random(3), tx, arrivals, z => z == east);
        check(moved == 0 && tx.Count == 0 && arrivals.Count == 0, "migration: nothing steps into a Safe zone that blocks migration");
        tx.Clear(); arrivals.Clear();
        var openPool = Pool();
        moved = LastWatchZones.PlanZoneMigration(from, openPool.MigrationSnapshot(), weighted, 1.0, 1.0, 1, 0,
            new Random(3), tx, arrivals, null);
        check(moved == 10 && arrivals[east] == 10 && openPool.ApplyMigration(tx.Values.ToArray()) && openPool.DormantCount == 10,
              "migration: without the block the same roll moves all ten and conserves the population");
    }

    static void Feed(Action<bool, string> check)
    {
        var (director, core, pool) = Director();
        var epi = Pin("nest", ZonePinType.Epicenter, 5, 5, 2);
        director.AddPin(epi);
        check(director.RunEpicenterFeed(110) == 2 && pool.DormantInZone(epi.Center) == 2, "Epicenter feeds 2 stored zombies at its centre");
        epi.EpicenterSunsetFeed = 20;
        core.Settings.DormantPopulationCap = 7;
        check(director.RunEpicenterFeed(110) == 5 && pool.DormantCount == 7, "Epicenter feed stops at DormantPopulationCap");
        core.Settings.DormantPopulationCap = 250;
        director.AddPin(Pin("fort", ZonePinType.Safe, 5, 5, 0));
        check(director.RunEpicenterFeed(110) == 0, "a Safe pin over the Epicenter centre stops the feed");
    }

    static void Persistence(Action<bool, string> check)
    {
        var world = new SaveWorld();
        var (director, _, _) = Director(world);
        director.AddPin(Pin("home", ZonePinType.Safe, 1, 2, 1));
        director.AddPin(Pin("nest", ZonePinType.Epicenter, -4, 7, 5));
        director.SavePins();
        string json = Encoding.UTF8.GetString(world.Data["seventhnightzombies-lastwatch-zones-v1"]);
        check(json.Contains("\"Version\":10") && json.Contains("\"Pins\""), "save: version 10 with the pin list");
        var (reloaded, _, _) = Director(world);
        check(reloaded.Pins.Count == 2 && reloaded.FindPin("NEST")?.ZoneX == -4 && reloaded.FindPin("home")?.Type == ZonePinType.Safe,
              "save: pins reload intact (names case-insensitive)");

        var old = new SaveWorld();
        old.Data["seventhnightzombies-lastwatch-zones-v1"] = Encoding.UTF8.GetBytes("{\"Version\":9,\"LastDailyRoll\":9,\"Zones\":[]}");
        var (fromV9, _, _) = Director(old);
        check(fromV9.Pins.Count == 0 && fromV9.SavePins(), "save: a v9 save loads with no pins and saves again");
        var v1 = new SaveWorld();
        v1.Data["seventhnightzombies-lastwatch-zones-v1"] = Encoding.UTF8.GetBytes("{\"Version\":1,\"Zones\":[]}");
        check(Director(v1).director.Pins.Count == 0, "save: a v1 save loads with no pins");

        bool Rejects(string pinsJson)
        {
            var bad = new SaveWorld();
            bad.Data["seventhnightzombies-lastwatch-zones-v1"] = Encoding.UTF8.GetBytes("{\"Version\":10,\"Zones\":[],\"Pins\":" + pinsJson + "}");
            try { Director(bad); return false; }
            catch (TargetInvocationException) { return bad.Callbacks > 0; }
        }
        check(Rejects("[null]"), "save: a null pin record stops the server instead of being dropped");
        check(Rejects("[{\"Name\":\"bad name!\",\"Type\":0}]"), "save: an invalid pin name is rejected");
        check(Rejects("[{\"Name\":\"a\",\"Type\":7}]"), "save: an unknown pin type is rejected");
        check(Rejects("[{\"Name\":\"a\",\"Type\":1,\"Radius\":11,\"Strength\":1.5,\"SpawnMultiplier\":1.5}]"), "save: an out-of-range radius is rejected");
        check(Rejects("[{\"Name\":\"a\",\"Type\":0},{\"Name\":\"A\",\"Type\":0}]"), "save: duplicate pin names are rejected");
        var future = new SaveWorld();
        future.Data["seventhnightzombies-lastwatch-zones-v1"] = Encoding.UTF8.GetBytes("{\"Version\":11,\"Zones\":[]}");
        bool refused = false;
        try { Director(future); } catch (TargetInvocationException) { refused = true; }
        check(refused, "save: a newer save version is refused");
    }

    static void Commands(Action<bool, string> check)
    {
        var world = new SaveWorld();
        var (director, _, _) = Director(world);
        var here = new WatchZone(0, 3, -2);
        check(director.PinCommand("list", here).Message.StartsWith("No zone pins"), "/zombiepin list with no pins");
        var add = director.PinCommand("add castle epicenter", here);
        var pin = director.FindPin("castle");
        check(add.Ok && pin != null && pin.ZoneX == 3 && pin.ZoneZ == -2 && pin.Radius == 5 && pin.EpicenterSunsetFeed == 2,
              "/zombiepin add places an Epicenter at the caller's zone with default radius 5");
        check(world.Data.ContainsKey("seventhnightzombies-lastwatch-zones-v1"), "/zombiepin add saves immediately");
        check(!director.PinCommand("add Castle threat", here).Ok, "/zombiepin add rejects duplicate names (any case)");
        check(!director.PinCommand("add x dragon", here).Ok && !director.PinCommand("add x 1", here).Ok, "/zombiepin add rejects unknown types");
        check(!director.PinCommand("add bad!name safe", here).Ok, "/zombiepin add rejects invalid names");
        check(!director.PinCommand("add fort safe", null).Ok, "/zombiepin add needs a player position");
        check(director.PinCommand("add fort safe 40", here).Ok && director.FindPin("fort").Radius == 10, "/zombiepin add clamps radius to 10");
        check(director.PinCommand("add wild threat", here).Ok && director.FindPin("wild").Radius == 3, "/zombiepin add threat default radius 3");
        check(director.FindPin("fort").Radius == 10 && director.FindPin("fort").BlockMigration, "Safe pins block migration by default");

        check(director.PinCommand("set castle strength 9", here).Ok && director.FindPin("castle").Strength == 5, "/zombiepin set clamps strength to 5");
        check(director.PinCommand("set castle alphachance 0.9", here).Ok && director.FindPin("castle").AlphaChance == 0.5, "/zombiepin set clamps alphachance to 0.5");
        check(director.PinCommand("set castle spawns -1", here).Ok && director.FindPin("castle").SpawnMultiplier == 0, "/zombiepin set clamps spawns to 0");
        check(director.PinCommand("set castle sunsetfeed 50", here).Ok && director.FindPin("castle").EpicenterSunsetFeed == 20, "/zombiepin set clamps sunsetfeed to 20");
        check(!director.PinCommand("set fort strength 2", here).Ok, "/zombiepin set refuses strength on a Safe pin");
        check(!director.PinCommand("set wild sunsetfeed 3", here).Ok, "/zombiepin set refuses sunsetfeed on a Threat pin");
        check(!director.PinCommand("set castle blockmigration true", here).Ok, "/zombiepin set refuses blockmigration on an Epicenter");
        check(director.PinCommand("set fort blockmigration off", here).Ok && !director.FindPin("fort").BlockMigration, "/zombiepin set toggles blockmigration");
        check(!director.PinCommand("set castle strength lots", here).Ok, "/zombiepin set rejects non-numbers");
        check(!director.PinCommand("set nobody radius 2", here).Ok, "/zombiepin set reports a missing pin");
        check(director.PinCommand("list", here).Message.Contains("castle") && director.PinCommand("list", here).Message.StartsWith("3 zone pin"),
              "/zombiepin list shows every pin");
        check(director.PinCommand("remove CASTLE", here).Ok && director.FindPin("castle") == null, "/zombiepin remove (any case)");
        check(!director.PinCommand("remove castle", here).Ok, "/zombiepin remove reports a missing pin");
        for (int i = director.Pins.Count; i < ZonePins.MaxPins; i++) director.AddPin(Pin("p" + i, ZonePinType.Threat, i, 0, 0));
        check(!director.PinCommand("add onemore safe", here).Ok, "/zombiepin add stops at 100 pins");
    }
}
