using System.Reflection;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

// 2.10: the gaps the one-page design sheets showed (docs/design-sheets).
public static class OnePageRegression
{
    public static void Run(Action<bool, string> check)
    {
        Senses(check);
        Lines(check);
        WorldRules(check);
        Scale(check);
        Queue(check);
        HordeNights(check);
        HeldGround(check);
        Ledger(check);
        Survivors(check);
        Settings(check);
        Assets(check);
    }

    static void Senses(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        double Range(bool sneak, bool sprint, bool hidden, bool horde = false) => ZombieSenses.NoticeRange(32, sneak, sprint, hidden, horde, c);
        check(Range(false, false, false) == 32 && Range(false, true, false) == 40, "walking 32 blocks, sprinting 40");
        check(Math.Abs(Range(true, false, false) - 12.8) < 1e-5 && Math.Abs(Range(false, false, true) - 20.8) < 1e-5, "sneaking 12.8, behind a wall 20.8");
        check(Math.Abs(Range(true, false, true) - 8.32) < 1e-5 && Math.Abs(Range(true, true, false) - 12.8) < 1e-5, "sneaking behind a wall 8.3; sneak wins over sprint");
        check(Range(false, false, true, true) == 32, "walls hide nobody during a horde");
        bool Get(double d, bool sneak, bool sprint, bool hidden, double roll = 0) => ZombieSenses.CanAcquire(d * d, 32, sneak, sprint, hidden, false, roll, c);
        check(Get(31.9, false, false, false) && !Get(32.1, false, false, false) && Get(39, false, true, false), "acquire limits in the open");
        check(!Get(25, false, false, true) && Get(20, false, false, true), "acquire limits behind a wall");
        check(Get(12, true, false, false, .2) && !Get(12, true, false, false, .3) && Get(3.9, true, false, true, .99), "sneaking: 25% a look, always within 4 blocks");
        bool Keep(double d, bool sneak, bool hidden, double roll = .99) => ZombieSenses.KeepsPrey(d * d, 32, sneak, false, hidden, false, roll, c);
        check(Keep(30, true, false), "sneaking in plain view does not shake a chasing zombie");
        check(Keep(30, false, true), "walking behind a wall does not shake it either");
        check(!Keep(30, true, true) && !Keep(8, true, true) && Keep(8, true, true, .1), "out of sight and sneaking does, most of the time");
        check(!Keep(41, false, false) && Keep(39, false, false), "a chase ends beyond the sprint range");
        var off = new Config { SprintDetectionRangeMultiplier = 1, HiddenDetectionRangeMultiplier = 1 }; off.Validate();
        check(ZombieSenses.NoticeRange(32, false, true, true, false, off) == 32, "both multipliers at 1 restore the old ranges");
        var bad = new Config { SprintDetectionRangeMultiplier = double.NaN, HiddenDetectionRangeMultiplier = 0 }; bad.Validate();
        check(bad.SprintDetectionRangeMultiplier == 1.25 && bad.HiddenDetectionRangeMultiplier == .1, "sense multipliers validated");
    }

    static void Lines(Action<bool, string> check)
    {
        var cells = new List<(int, int, int)>();
        SightLine.Walk(.5, .5, .5, 4.5, .5, .5, (x, y, z) => { cells.Add((x, y, z)); return false; });
        check(cells.SequenceEqual(new[] { (0, 0, 0), (1, 0, 0), (2, 0, 0), (3, 0, 0), (4, 0, 0) }), "walk visits every cell in order");
        var rand = new Random(7);
        bool exact = true;
        for (int n = 0; n < 300 && exact; n++)
        {
            double P() => rand.NextDouble() * 40 - 20;
            double x0 = P(), y0 = P(), z0 = P(), x1 = P(), y1 = P(), z1 = P();
            var seen = new HashSet<(int, int, int)>(); (int, int, int) last = default;
            SightLine.Walk(x0, y0, z0, x1, y1, z1, (x, y, z) => { seen.Add((x, y, z)); last = (x, y, z); return false; });
            exact &= last == ((int)Math.Floor(x1), (int)Math.Floor(y1), (int)Math.Floor(z1));
            for (int i = 0; i <= 2000 && exact; i++)
            {
                double t = i / 2000.0, X = x0 + (x1 - x0) * t, Y = y0 + (y1 - y0) * t, Z = z0 + (z1 - z0) * t;
                // Skip samples within rounding of a cell border.
                if (new[] { X, Y, Z }.Any(v => Math.Abs(v - Math.Round(v)) < 1e-6)) continue;
                exact &= seen.Contains(((int)Math.Floor(X), (int)Math.Floor(Y), (int)Math.Floor(Z)));
            }
        }
        check(exact, "300 random lines: no cell is skipped and each ends in the target's cell");

        var air = new Block { BlockId = 0, CollisionBoxes = null };
        var wall = new Block { BlockId = 1, CollisionBoxes = new[] { new Cuboidf(0, 0, 0, 1, 1, 1) } };
        var openDoor = new Block { BlockId = 2, CollisionBoxes = new[] { new Cuboidf(0, 0, 0, 1, 1, .125f) } };
        var glass = new Block { BlockId = 3, CollisionBoxes = new[] { new Cuboidf(0, 0, 0, 1, 1, 1) } };
        foreach (var face in BlockFacing.ALLFACES) { openDoor.SideOpaque[face.Index] = false; glass.SideOpaque[face.Index] = false; }
        var placed = new Dictionary<(int, int, int), Block>();
        var blocks = Fake.Make<IBlockAccessor>((m, a) =>
            m.Name == "GetBlock" && a[0] is BlockPos p ? placed.GetValueOrDefault((p.X, p.Y, p.Z), air) : null);
        Vec3d from = new(.5, 1.5, .5), to = new(4.5, 1.5, .5);
        check(SightLine.Clear(blocks, from, to, 0) && !SightLine.Hidden(blocks, from, to, 0), "open air: clear and visible");
        placed[(2, 1, 0)] = openDoor;
        check(SightLine.Clear(blocks, from, to, 0) && !SightLine.Hidden(blocks, from, to, 0), "an open door no longer shields a player");
        placed[(2, 1, 0)] = glass;
        check(!SightLine.Clear(blocks, from, to, 0) && !SightLine.Hidden(blocks, from, to, 0), "glass stops a bite but hides nobody");
        placed[(2, 1, 0)] = wall;
        check(!SightLine.Clear(blocks, from, to, 0) && SightLine.Hidden(blocks, from, to, 0), "a wall stops both");
        placed.Clear(); placed[(4, 1, 0)] = wall;
        check(!SightLine.Hidden(blocks, from, to, 0), "the block a player's own eyes are in never hides them");
        placed.Clear(); placed[(37, 1, 0)] = wall;
        check(!SightLine.Clear(blocks, from, new Vec3d(60.5, 1.5, .5), 0), "a thin wall on a long line is never stepped over");
    }

    static void WorldRules(Action<bool, string> check)
    {
        check(VanillaPlayRules.ParseGraceDays("5") == 5 && VanillaPlayRules.ParseGraceDays("-1") == 0 &&
              VanillaPlayRules.ParseGraceDays(null) == 0 && VanillaPlayRules.ParseGraceDays("soon") == 0, "grace timer text");
        check(VanillaPlayRules.GraceDaysLeft(2, 5, true) == 3 && VanillaPlayRules.GraceDaysLeft(6, 5, true) == 0 &&
              VanillaPlayRules.GraceDaysLeft(2, 5, false) == 0, "grace days left");
        var c = new Config(); c.Validate();
        check(VanillaPlayRules.DeadSettle(3.5, false, false, c) && !VanillaPlayRules.DeadSettle(3.9, false, false, c), "the dead settle by day only");
        check(!VanillaPlayRules.DeadSettle(3.5, true, false, c) && !VanillaPlayRules.DeadSettle(3.5, false, true, c), "not during a horde or a storm");
        c.ZombieSpawnNightOnly = false;
        check(!VanillaPlayRules.DeadSettle(3.5, false, false, c), "servers with daytime zombies keep them up");
    }

    static void Scale(Action<bool, string> check)
    {
        check(ServerScaleRules.ActiveCap(250, 1, 400, 1) == 250 && ServerScaleRules.ActiveCap(250, 1, 400, 50) == 250 &&
              ServerScaleRules.ActiveCap(250, 1, 400, 150) == 350 && ServerScaleRules.ActiveCap(250, 1, 400, 300) == 400, "active cap follows players up to the ceiling");
        check(ServerScaleRules.ActiveCap(0, 1, 400, 300) == 0 && ServerScaleRules.ActiveCap(600, 1, 400, 300) == 600 &&
              ServerScaleRules.ActiveCap(250, 0, 400, 300) == 250, "no cap stays no cap; a high cap is never lowered; 0 per player is fixed");
        check(ServerScaleRules.StoreCap(250, 25, 1) == 250 && ServerScaleRules.StoreCap(250, 25, 10) == 250 &&
              ServerScaleRules.StoreCap(250, 25, 300) == 7500 && ServerScaleRules.StoreCap(0, 25, 300) == 0, "storage follows known players");
        check(ServerScaleRules.ZoneMayAdd(100, 149, 250, 100), "under 60% of the cap everyone may add");
        check(!ServerScaleRules.ZoneMayAdd(2, 150, 250, 100) && ServerScaleRules.ZoneMayAdd(1, 150, 250, 100), "above it, 100 zones get 2 each");
        check(ServerScaleRules.ZoneMayAdd(100, 200, 250, 1) && !ServerScaleRules.ZoneMayAdd(125, 200, 250, 2) &&
              ServerScaleRules.ZoneMayAdd(999, 999, 0, 5), "one zone may use it all, two get half each, no cap means no shares");
        // 100 zones that each want 20 zombies: before, the first 13 zones took all 250.
        int cap = 250, total = 0; var held = new int[100]; bool added = true;
        while (added)
        {
            added = false;
            for (int zone = 0; zone < 100; zone++)
                for (int n = 0; n < 3 && total < cap && held[zone] < 20 && ServerScaleRules.ZoneMayAdd(held[zone], total, cap, 100); n++)
                { held[zone]++; total++; added = true; }
        }
        check(held.All(h => h >= 2) && held.Max() <= 6, $"100 busy zones all get zombies (fewest {held.Min()}, most {held.Max()})");
        check(ServerScaleRules.ScanInterval(.85, 100, 160) == .85 && Math.Abs(ServerScaleRules.ScanInterval(.85, 400, 160) - 2.75) < 1e-9 &&
              ServerScaleRules.ScanInterval(.85, 400, 0) == .85, "looks for prey stretch evenly once the budget is full");
    }

    static void Queue(Action<bool, string> check)
    {
        var queue = new HordeWaveQueue();
        var got = new Dictionary<string, int>();
        var done = new List<HordeWaveQueue.Entry>();
        foreach (var uid in new[] { "a", "b", "c" }) queue.Add(uid, 5, 3);
        int room = 9;
        queue.Run(100, uid => { if (room == 0) return null; room--; got[uid] = got.GetValueOrDefault(uid) + 1; return true; }, done.Add);
        check(got.Values.All(n => n == 3) && queue.Count == 0 && done.All(e => e.Placed == 3 && e.Need == 3), "a short wave is shared evenly, 3 each");
        queue.Add("a", 5); int tries = 0;
        check(queue.Run(4, _ => { tries++; return true; }, null) == 4 && queue.Count == 1 && tries == 4, "one slice never goes over its budget");
        check(queue.Run(4, _ => true, null) == 1 && queue.Count == 0, "the next slice finishes the wave");
        queue.Add("shut", 5); queue.Add("open", 2); tries = 0; done.Clear();
        queue.Run(100, uid => { if (uid == "open") return true; tries++; return false; }, done.Add);
        check(tries == HordeWaveQueue.MaxFailures && done.Count == 2 && done.Single(e => e.Uid == "shut").Missing == 5, "a player with no room around them is given up on, not retried for ever");
        queue.Add("", 5); queue.Add("x", 0);
        check(queue.Count == 0, "empty entries ignored");
    }

    static void HordeNights(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        check(new[] { 0, 1, 2, 3, 4, 8, 50 }.Select(h => HordeNightRules.ExtraPerWave(h, c)).SequenceEqual(new[] { 0, 0, 1, 1, 2, 4, 4 }), "waves grow one zombie every second night held, at most 4");
        check(HordeNightRules.ExtraPerWave(50, new Config { HordeGrowthEvery = 0 }) == 0, "growth can be off");
        check(HordeNightRules.NextHeld(3, false) == 4 && HordeNightRules.NextHeld(3, true) == 2 && HordeNightRules.NextHeld(0, true) == 0, "holding adds a night, dying takes one");
        string solo = HordeNightRules.Report(true, 7, 7, 12, 1, 0, 2, 21);
        check(solo.Contains("You put down 7 of them, out of 12 that came.") && solo.Contains("Nobody fell.") && solo.Contains("held 2 seventh nights") && solo.Contains("night 21"), "solo report: " + solo);
        string many = HordeNightRules.Report(false, 0, 30, 40, 3, 1, 0, 14);
        check(many.Contains("none of them down; together, 3 defenders put down 30 of the 40") && many.Contains("1 defender fell.") && !many.Contains("held"), "team report, summoned horde: " + many);
    }

    static void HeldGround(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        int max = HeldGroundRules.MaxHeld(c);
        check(max == 4, "four nights at most by default");
        check(HeldGroundRules.Next(0, true, true, 0, max) == 1 && HeldGroundRules.Next(4, true, true, 0, max) == 4, "a clear night counts, up to the limit");
        check(HeldGroundRules.Next(2, true, false, 0, max) == 2 && HeldGroundRules.Next(2, false, true, 0, max) == 1 && HeldGroundRules.Next(3, true, true, 1, max) == 1,
            "dead still there: no change; nobody home: one back; a death: two back");
        check(Enumerable.Range(0, 5).Select(h => HeldGroundRules.AmbientLimit(5, h, c)).SequenceEqual(new[] { 5, 4, 3, 2, 1 }), "new zombies per night: 5 4 3 2 1");
        check(HeldGroundRules.AmbientLimit(5, 4, new Config { HeldGroundEnabled = false }) == 5 && HeldGroundRules.AmbientLimit(0, 3, c) == 0, "off switch; a zero quota stays zero");
        check(HeldGroundRules.Message(2, 2, 3) == null && HeldGroundRules.Message(0, 1, 4).Contains("at most 4 will rise") &&
              HeldGroundRules.Message(1, 0, 5).Contains("taken this ground back"), "messages only on change");

        check(HeldGroundRules.Stragglers(0) == null && HeldGroundRules.Stragglers(1).Contains("1 of the dead is") && HeldGroundRules.Stragglers(3).Contains("3 of the dead are") &&
              HeldGroundRules.Stragglers(4) == null, "the last few stragglers are pointed out, a crowd is not");

        // Through the real director: quota, bell and save.
        var world = new StabilityRegression.World();
        var director = StabilityRegression.Director(world, out var zones);
        var core = (SeventhNightSystem)typeof(LastWatchZones).GetField("core", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(director)!;
        var zone = new WatchZone(0, 2, 3);
        zones[zone] = new WatchZoneState { Dimension = 0, X = 2, Z = 3, HeldNights = 3 };
        check(director.AmbientLimit(zone) == 2 && director.AmbientLimit(new WatchZone(0, 9, 9)) == 5, "held ground lowers only its own zone's quota");
        core.Settings.HeldGroundEnabled = false;
        check(director.AmbientLimit(zone) == 5, "live switch");
        check(LastWatchZones.HasZoneStateWorthSaving(zones[zone]) && JObject.FromObject(zones[zone])["HeldNights"] != null &&
              JObject.FromObject(new WatchZoneState())["HeldNights"] == null, "held nights saved, zero omitted");
    }

    static void Ledger(Action<bool, string> check)
    {
        var rand = new Random(3);
        var zones = new HashSet<WatchZone>();
        for (int i = 0; i < 5000; i++) zones.Add(new WatchZone(rand.Next(3) - 1, rand.Next(-400, 400), rand.Next(-400, 400)));
        foreach (int edge in new[] { -33, -32, -31, -1, 0, 1, 31, 32, 33 }) zones.Add(new WatchZone(0, edge, -edge));
        check(ExploredLedger.Unpack(ExploredLedger.Pack(zones)).ToHashSet().SetEquals(zones), "explored zones survive packing, negatives and dimensions included");
        check(ExploredLedger.Pack(Array.Empty<WatchZone>()) == null && ExploredLedger.Unpack(null).Count == 0, "empty ledger");
        bool threw = false; try { ExploredLedger.Unpack("not base64!"); } catch (InvalidDataException) { threw = true; }
        bool cut = false; try { ExploredLedger.Unpack(ExploredLedger.Pack(zones)![..40]); } catch (InvalidDataException) { cut = true; }
        check(threw && cut, "damaged ledgers are refused");
        var big = new List<WatchZone>();
        for (int x = 0; x < 400; x++) for (int z = 0; z < 400; z++) big.Add(new WatchZone(0, x, z));
        int packed = ExploredLedger.Pack(big)!.Length, json = JsonConvert.SerializeObject(big).Length;
        check(packed * 100 < json, $"160,000 zones: {packed / 1024} KB packed, {json / 1024} KB as the old list");
    }

    static void Survivors(Action<bool, string> check)
    {
        var s = new StoredSurvivor { X = 0, Z = 0, Dimension = 0, OwnerUid = "me" };
        bool Wake(double x, bool owner, bool night, double any, bool full) => SurvivorStorage.ShouldWake(s, x, 0, 0, owner, night, any, full);
        check(Wake(39, false, false, 40, false) && !Wake(41, false, false, 40, false), "by day a stored survivor wakes within 40 blocks");
        check(Wake(90, false, true, 40, false) && !Wake(90, false, false, 0, false) && !Wake(5, false, false, 0, false), "by night within a zone's width; 0 = nights only");
        check(!Wake(10, false, true, 40, true) && Wake(10, true, false, 40, true), "a full server still wakes it for its owner");
        check(!SurvivorStorage.ShouldWake(s, 1, 0, 1, true, true, 40, false), "not across dimensions");
        s.Awake = true; check(!Wake(1, true, true, 40, false), "never twice");
    }

    static void Settings(Action<bool, string> check)
    {
        var c = new Config(); c.Validate();
        check(c.RespectWorldMonsterSettings && c.DeadSettleByDay && c.SleepDangerBlocks == 24 && !c.HordeSiegesClaims && c.HeldGroundEnabled, "2.10 defaults");
        var old = new Config { MaxActiveZombies = 120, DormantPopulationCap = 90 };
        JsonConvert.PopulateObject("{\"MaxActiveZombies\":120,\"DormantPopulationCap\":90}", old); old.Validate();
        check(ServerScaleRules.ActiveCap(old.MaxActiveZombies, old.ActiveZombiesPerExtraPlayer, old.ActiveZombieCeiling, 20) == 120 &&
              ServerScaleRules.StoreCap(old.DormantPopulationCap, old.StoredZombiesPerExtraPlayer, 8) == 90, "an admin's own caps hold on small servers");
        foreach (var key in new[] { "worldmonstersettings", "daysettle", "sleepdanger", "storedperplayer", "activeperplayer", "activeceiling", "hordegrowth",
                     "hordegrowthmax", "heldground", "heldgroundminimum", "hordeclaims", "sprintdetection", "hiddendetection", "survivorwake" })
            check(AdminConfiguration.Keys.TryGetValue(key, out var field) && StandaloneConfigStorage.FileFor(field) == StandaloneConfigStorage.MainFile, "2.10 setting editable and in the main file: " + key);
    }

    static void Assets(Action<bool, string> check)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "modinfo.json"))) root = root.Parent;
        string A(string path) => File.ReadAllText(Path.Combine(root!.FullName, "assets/seventhnightzombies", path));
        var brew = JObject.Parse(A("recipes/cooking/mycobiotic.json"));
        var rot = JObject.Parse(A("recipes/cooking/rotconcentrate.json"));
        int perConcentrate = (int)rot["ingredients"]![0]!["minQuantity"]! * (int)rot["ingredients"]![0]!["portionSizeLitres"]!;
        int perBrew = (int)brew["cooksInto"]!["quantity"]!;
        var c = new Config();
        int rotNeeded = (int)Math.Ceiling(c.CureDosesRequired / (double)perBrew) * perConcentrate;
        // Two nights of solo play: ten new zombies a night in reach is generous.
        check(rotNeeded == 48 && rotNeeded / c.CorpseRot <= 16, $"a full cure needs {rotNeeded} rot, {rotNeeded / c.CorpseRot} zombies");
        var lang = JObject.Parse(A("lang/en.json"));
        var pages = Directory.GetFiles(Path.Combine(root!.FullName, "assets/seventhnightzombies/config/handbook"), "*.json");
        check(pages.Length == 4 && pages.All(p =>
        {
            var page = JObject.Parse(File.ReadAllText(p));
            string Text(string key) => (string)lang[((string)page[key]!).Replace("seventhnightzombies:", "")];
            return ((string)page["pageCode"]!).StartsWith("lastwatch-") && Text("title")?.Length > 5 && Text("text")?.Length > 200 && !Text("text").Contains('{');
        }), "four handbook pages, each with its title and text");
        foreach (var file in Directory.GetFiles(Path.Combine(root.FullName, "assets/seventhnightzombies/entities"), "*.json"))
        {
            var entity = JObject.Parse(File.ReadAllText(file));
            check(entity["attributes"]?["knockbackResistance"] == null, "knockback resistance sits where the engine reads it: " + Path.GetFileName(file));
        }
    }
}

public static partial class VariantRegression
{
    // 2.10 through the real server code.
    public static void RunOnePage(Action<bool, string> check)
    {
        // --- the world's own monster settings
        var f = new Fixture(); f.Day = 2.9;
        f.Core.SetWorldRulesForTests(5, false);
        check(f.Core.GraceDaysLeft > 2 && !f.Core.AutomaticSpawnWindowOpen() && !f.Core.DormantWakeWindowOpen(), "grace timer closes spawns and wakes");
        f.Day = 6.8;
        f.Core.Settings.RespectWorldMonsterSettings = true;
        f.Core.SetWorldRulesForTests(30, false);
        check(!f.Core.TryStartScheduledHordeBeforeMigration(true), "no scheduled horde inside the grace timer");
        f.Core.Settings.RespectWorldMonsterSettings = false;
        check(f.Core.GraceDaysLeft == 0 && f.Core.AutomaticSpawnWindowOpen(), "the setting can be ignored");
        f.Core.Settings.RespectWorldMonsterSettings = true;
        f.Core.SetWorldRulesForTests(0, false);
        check(f.Core.CanZombieTarget(f.Player), "ordinary world: players are prey");
        f.Core.SetWorldRulesForTests(0, true);
        check(!f.Core.CanZombieTarget(f.Player), "never-hostile world: players are left alone");
        f.Core.SetWorldRulesForTests(0, false);

        // --- prey types are judged once, and again when the lists change
        check(f.Core.CanZombieTarget(f.Target) && f.Core.CanZombieTarget(f.Target), "modded creature is prey, twice the same answer");
        f.Core.Settings.TargetBlacklist = ["seventhnightzombies:testnpc"];
        check(!f.Core.CanZombieTarget(f.Target), "a new blacklist takes effect at once");
        f.Core.Settings.TargetBlacklist = [];

        // --- noticing players
        f = new Fixture(); f.Day = 2.9;
        var z = f.Zombie("zombie"); z.Pos.SetPos(0, 65, 0);
        Entity Prey() { f.Now += 3000; return (Entity)typeof(Zombie).GetMethod("FindPrey", Hidden)!.Invoke(z, null); }
        f.Player.Pos.SetPos(30, 65, 0);
        check(ReferenceEquals(Prey(), f.Player), "a walking player is noticed at 30 blocks");
        f.Blocked = true;
        check(Prey() == null, "not through solid ground");
        f.Player.Pos.SetPos(18, 65, 0);
        check(ReferenceEquals(Prey(), f.Player), "but heard through it at 18");
        f.Blocked = false; f.Player.Pos.SetPos(30, 65, 0); f.Player.Controls.Sneak = true;
        check(Prey() == null, "a sneaking player is not noticed at 30 blocks");
        Set(z, "target", f.Player);
        check(Enumerable.Range(0, 20).All(_ => ReferenceEquals(Prey(), f.Player)), "a chasing zombie never forgets a sneaking player it can see (no flicker)");
        f.Blocked = true;
        check(Prey() == null, "break its sight and sneak: it loses you");
        f.Blocked = false; f.Player.Controls.Sneak = false;

        // --- settling by day
        f.Core.RefreshDayRhythm();
        check(!f.Core.DeadSettleNow, "2.9 = night: nothing settles early");
        f.Day = 3.5; f.Core.RefreshDayRhythm();
        check(f.Core.DeadSettleNow && f.Core.DayKeepActiveRadius == 24, "noon: the dead settle, kept up within 24 blocks");
        bool Expires(Zombie who, float seconds) => (bool)typeof(Zombie).GetMethod("AdvanceIdleTimer", Hidden)!.Invoke(who, [seconds, false])!;
        check(!Expires(z, 44) && Expires(z, 2), "an idle zombie settles after 45 s by day");
        var carrier = f.Survivor();
        check(!Expires(carrier, 100), "a body with someone's belongings keeps the ordinary five minutes");
        f.Core.Settings.DeadSettleByDay = false; f.Core.RefreshDayRhythm();
        check(!Expires(f.Zombie("zombie"), 100), "switch off: same rules as at night");
        f.Core.Settings.DeadSettleByDay = true;

        // --- sleeping
        f = new Fixture(true); f.Day = 2.9;
        check(f.Core.SleepBlockedReason(f.Player) == null, "a quiet night lets you sleep");
        var hunter = f.Zombie("zombie"); hunter.Pos.SetPos(10, 65, 0); Call(f.Core, "TrackZombie", hunter); f.Loaded[hunter.EntityId] = hunter;
        check(f.Core.SleepBlockedReason(f.Player) == null, "a zombie that is not hunting you does not matter");
        Set(hunter, "target", f.Player);
        check(f.Core.SleepBlockedReason(f.Player) != null, "one that hunts you does");
        hunter.Pos.SetPos(40, 65, 0);
        check(f.Core.SleepBlockedReason(f.Player) == null, "not from 40 blocks away");
        hunter.Pos.SetPos(10, 65, 0); f.Core.Settings.SleepDangerBlocks = 0;
        check(f.Core.SleepBlockedReason(f.Player) == null, "off switch");

        // --- a horde night, start to finish
        f = new Fixture(true) { Terrain = 64 }; f.Day = 6.75; f.Now = 1000;
        f.Core.SetWorldRulesForTests(0, false);
        f.Player.Attributes.SetInt(SeventhNightSystem.HordesHeldKey, 5);
        SilentServerPlayer.Messages.Clear();
        int came = (int)Call(f.Core, "BeginHorde", true);
        check(f.Core.Horde && came >= 3 && came == f.Spawned.OfType<Zombie>().Count(), $"opening wave placed at once on a small server ({came})");
        check(f.Core.PendingHorde.Count == 0, "nothing left in line");
        check(f.Core.SleepBlockedReason(f.Player) != null, "nobody sleeps through a horde");
        var fallen = f.Spawned.OfType<Zombie>().First();
        var blow = new DamageSource { Source = EnumDamageSource.Player, SourceEntity = f.Player };
        f.Core.NoteZombiePutDown(blow, 1);
        f.Core.NoteZombiePutDown(blow, 3);
        f.Core.NoteZombiePutDown(null, 1);
        SilentServerPlayer.Messages.Clear();
        Call(f.Core, "EndHorde");
        check(SilentServerPlayer.Messages.Count == 1 && SilentServerPlayer.Messages[0].Contains("You put down 4 of them") && SilentServerPlayer.Messages[0].Contains("held 6 seventh nights"),
            "the end says how it went: " + string.Join(" / ", SilentServerPlayer.Messages));
        check(SeventhNightSystem.HordesHeld(f.Player) == 6, "one more night held");
        Call(f.Core, "BeginHorde", true);
        Call(f.Core, "NoteHordeDeath", "test");
        Call(f.Core, "EndHorde");
        check(SeventhNightSystem.HordesHeld(f.Player) == 5, "dying in a horde takes one back");
        Call(f.Core, "BeginHorde", false);
        Call(f.Core, "EndHorde");
        check(SeventhNightSystem.HordesHeld(f.Player) == 5, "a summoned horde changes nothing");

        // --- a full server: the wave is cut short evenly and retried, never searched for ever
        f = new Fixture(true) { Terrain = 64 }; f.Day = 6.75; f.Now = 1000; f.Core.SetWorldRulesForTests(0, false); f.Blocked = true;
        check((int)Call(f.Core, "BeginHorde", true) == 0 && f.Core.PendingHorde.Count == 0, "no room anywhere: nothing placed, nothing stuck in line");
        var pending = (Dictionary<string, int>)typeof(SeventhNightSystem).GetField("pendingOpeningZombies", Hidden)!.GetValue(f.Core)!;
        check(pending.GetValueOrDefault("test") == 3, "the promised three are tried again later");
        f.Blocked = false;
        Call(f.Core, "RetryOpeningHordeWave");
        check(pending.Count == 0 && f.Spawned.OfType<Zombie>().Count() == 3, "and arrive once there is room");

        // --- caps follow the server
        f.Core.SetPlayerCountsForTests(150, 300);
        check(f.Core.ActiveCap == 250, "the active cap stays put until an admin lets it grow");
        f.Core.Settings.ActiveZombiesPerExtraPlayer = 1;
        check(f.Core.ActiveCap == 350 && f.Core.StoreCap == 7500, "150 online and 300 known players: 350 active, 7500 stored");
        f.Core.SetPlayerCountsForTests(1, 1);
        check(f.Core.ActiveCap == 250 && f.Core.StoreCap == 250, "a small server keeps 250 and 250");
    }
}
