using SeventhNightZombies;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

// 2.3 horde entity: one creature drawn as up to ten zombie bodies, 200 health,
// a body falls every 20 damage, formed from 10 of a zone's 15+ stored zombies.
public static partial class VariantRegression
{
    public static void RunHorde(Action<bool, string> check)
    {
        var c = new Config();
        // ---- health -> bodies
        check(HordeEntityRules.MembersAlive(200, 200, 10) == 10, "horde: full health, all 10 bodies stand");
        check(HordeEntityRules.MembersAlive(181, 200, 10) == 10, "horde: 19 damage drops no body");
        check(HordeEntityRules.MembersAlive(180, 200, 10) == 9, "horde: 20 damage drops one body");
        check(HordeEntityRules.MembersAlive(155, 200, 10) == 8, "horde: one 45-damage hit drops two bodies");
        check(HordeEntityRules.MembersAlive(20, 200, 10) == 1, "horde: 20 health left, one body");
        check(HordeEntityRules.MembersAlive(.5, 200, 10) == 1, "horde: a sliver of health keeps the last body");
        check(HordeEntityRules.MembersAlive(0, 200, 10) == 0 && HordeEntityRules.MembersAlive(-5, 200, 10) == 0,
            "horde: no health, no bodies");
        check(HordeEntityRules.MembersAlive(double.NaN, 200, 10) == 0 && HordeEntityRules.MembersAlive(50, 0, 10) == 0,
            "horde: invalid health values give no bodies, never an exception");
        check(HordeEntityRules.MembersAlive(500, 200, 10) == 10, "horde: overheal never adds bodies");
        check(HordeEntityRules.MembersAlive(150, 300, 6) == 3, "horde: other health and member settings share evenly");

        // ---- damage scales with bodies left, never below a normal hit
        check(Math.Abs(HordeEntityRules.MeleeDamage(10, c) - 4) < 1e-5, "horde damage: 4 at 10 bodies");
        check(Math.Abs(HordeEntityRules.MeleeDamage(6, c) - 2.4f) < 1e-5, "horde damage: 2.4 at 6 bodies");
        check(HordeEntityRules.MeleeDamage(5, c) == 2 && HordeEntityRules.MeleeDamage(1, c) == 2,
            "horde damage: a normal zombie hit at 5 or fewer bodies");

        // ---- forming from storage
        check(!HordeEntityRules.ZoneCanForm(14, 14, c), "horde: 14 stored zombies are not enough");
        check(HordeEntityRules.ZoneCanForm(15, 15, c), "horde: 15 stored zombies can form a horde");
        check(!HordeEntityRules.ZoneCanForm(15, 9, c), "horde: needs 10 stored normals (Alphas never join)");
        check(!HordeEntityRules.ZoneCanForm(50, 50, new Config { HordeEntityEnabled = false }), "horde: disabled setting stops forming");
        check(!HordeEntityRules.ZoneCanForm(50, 50, new Config { HordeEntityMaxActive = 0 }), "horde: max active 0 stops forming");

        // ---- model bodies to hide
        check(HordeEntityRules.HiddenBodyElements(10).Length == 0, "horde model: all bodies shown at 10");
        static string[] Bodies(string[] hidden) => hidden.Where(n => !n.Contains('_')).ToArray();
        check(Bodies(HordeEntityRules.HiddenBodyElements(7)).SequenceEqual(new[] { "B08", "B09", "B10" }), "horde model: outer bodies vanish first");
        check(HordeEntityRules.HiddenBodyElements(7).Length == 3 * 13 &&
              HordeEntityRules.HiddenBodyElements(7).Contains("B09_Head") && HordeEntityRules.HiddenBodyElements(7).Contains("B10_LowerFootR"),
            "horde model: a fallen body's parts are listed with it (no engine warnings)");
        check(Bodies(HordeEntityRules.HiddenBodyElements(1)).Length == 9 && !HordeEntityRules.HiddenBodyElements(1).Any(n => n.StartsWith("B01")),
            "horde model: the centre body B01 is the last one standing");
        check(Bodies(HordeEntityRules.HiddenBodyElements(0)).Length == 9, "horde model: a dead horde still shows its corpse body");
        check(HordeEntityRules.SelectionWidth(10) > HordeEntityRules.SelectionWidth(5) &&
              HordeEntityRules.SelectionWidth(5) > HordeEntityRules.SelectionWidth(1), "horde: hitbox shrinks as bodies fall");

        // ---- config
        check(c.HordeEntityEnabled && c.HordeEntityMembers == 10 && c.HordeEntityHealth == 200 &&
              c.HordeEntityDormantThreshold == 15 && c.HordeEntityMaxActive == 4 &&
              Math.Abs(c.HordeEntityDamagePerMember - .4f) < 1e-6 && Math.Abs(c.HordeEntitySpeedMultiplier - .8f) < 1e-6,
            "horde config defaults (on, 10 bodies, 200 health, 15 stored, 4 max, 0.4/body, 0.8 speed)");
        var bounds = new Config { HordeEntityMembers = 99, HordeEntityHealth = float.NaN, HordeEntityDormantThreshold = 3,
            HordeEntityMaxActive = 99, HordeEntityDamagePerMember = 9, HordeEntitySpeedMultiplier = 0 };
        bounds.Validate();
        check(bounds.HordeEntityMembers == 10 && bounds.HordeEntityHealth == 200 && bounds.HordeEntityDormantThreshold == 10 &&
              bounds.HordeEntityMaxActive == 20 && bounds.HordeEntityDamagePerMember == 2 && Math.Abs(bounds.HordeEntitySpeedMultiplier - .3f) < 1e-6,
            "horde config clamps (members<=10 bodies in the model, threshold>=members)");
        var low = new Config { HordeEntityMembers = 1, HordeEntityHealth = 5 }; low.Validate();
        check(low.HordeEntityMembers == 2 && low.HordeEntityHealth == 20, "horde config lower bounds");
        foreach (var name in new[] { nameof(Config.HordeEntityEnabled), nameof(Config.HordeEntityMembers), nameof(Config.HordeEntityHealth),
                     nameof(Config.HordeEntityDormantThreshold), nameof(Config.HordeEntityMaxActive) })
            check(StandaloneConfigStorage.MainOwns(name), $"{name} is in the main config");
        check(!StandaloneConfigStorage.MainOwns(nameof(Config.HordeEntityDamagePerMember)) &&
              !StandaloneConfigStorage.MainOwns(nameof(Config.HordeEntitySpeedMultiplier)), "horde tuning lives in the advanced config");
        foreach (var (shortName, field) in new[] { ("hordeentity", nameof(Config.HordeEntityEnabled)), ("hordemembers", nameof(Config.HordeEntityMembers)),
                     ("hordehealth", nameof(Config.HordeEntityHealth)), ("hordethreshold", nameof(Config.HordeEntityDormantThreshold)),
                     ("hordemaxactive", nameof(Config.HordeEntityMaxActive)) })
            check(AdminConfiguration.Keys.TryGetValue(shortName, out var mapped) && mapped == field, $"/zombieconfig {shortName} sets {field}");

        // ---- waking a horde from a crowded zone (fake server)
        var zone = new WatchZone(0, 0, 0);
        Fixture Night()
        {
            var f = new Fixture(); f.Day = .9; // 21:36
            var director = new LastWatchZones();
            typeof(LastWatchZones).GetField("core", Hidden)!.SetValue(director, f.Core);
            typeof(SeventhNightSystem).GetProperty("WorldDirector")!.SetValue(f.Core, director);
            return f;
        }
        void Store(Fixture f, int normals, int alphas = 0)
        {
            var pool = (ZombiePopulation)f.Core.Population;
            for (int i = 0; i < normals; i++) pool.AddPending(new Vec3d(20, 65, 20), 0, false);
            for (int i = 0; i < alphas; i++) pool.AddPending(new Vec3d(20, 65, 20), 0, true);
        }
        void Load(Fixture f, Entity e) => ((System.Collections.IDictionary)f.World.LoadedEntities)[e.EntityId] = e;
        var at = new Vec3d(20.5, 65, 20.5);

        var fx = Night(); Store(fx, 14, 1);
        var pool0 = (ZombiePopulation)fx.Core.Population;
        check(fx.Core.DormantWakeWindowOpen(), "horde fixture: night wake window open");
        check(pool0.TryReactivateAtZone(zone, at, 0) && fx.Spawned.Last() is HordeZombie h0 && h0.Members == 10 && h0.MembersAlive == 10,
            "horde: a zone holding 15 stored zombies wakes 10 of them as one horde");
        var horde = (HordeZombie)fx.Spawned.Last();
        check(pool0.DormantCount == 5 && pool0.MigrationSnapshot().Sum(x => x.Alpha) == 1 && pool0.VerifyDormantCount(),
            "horde: exactly 10 normals leave storage; the Alpha stays stored");
        check(fx.Core.ActiveZombieCount == 10 && fx.Core.ActiveHordeCount == 1, "horde: counts as its 10 bodies toward the active cap");
        check(fx.Spawned.Count(e => e is HordeZombie) == 1, "horde: one creature, not ten");
        Load(fx, horde);
        check(pool0.TryReactivateAtZone(zone, at, 0) && fx.Spawned.Last() is not HordeZombie && pool0.DormantCount == 4,
            "horde: below the threshold the zone wakes single zombies again");

        fx = Night(); Store(fx, 30);
        var pool1 = (ZombiePopulation)fx.Core.Population;
        pool1.TryReactivateAtZone(zone, at, 0); Load(fx, fx.Spawned.Last());
        check(pool1.TryReactivateAtZone(zone, at, 0) && fx.Spawned.Last() is not HordeZombie && pool1.DormantCount == 19,
            "horde: at most one horde per zone at a time");
        var elsewhere = new WatchZone(0, 1, 0);
        for (int i = 0; i < 16; i++) pool1.AddPending(new Vec3d(120, 65, 20), 0, false); // one wakes alone below
        fx.Core.Settings.HordeEntityMaxActive = 1;
        check(pool1.TryReactivateAtZone(elsewhere, new Vec3d(120.5, 65, 20.5), 0) && fx.Spawned.Last() is not HordeZombie,
            "horde: HordeEntityMaxActive limits hordes across the world");
        fx.Core.Settings.HordeEntityMaxActive = 4;
        check(pool1.TryReactivateAtZone(elsewhere, new Vec3d(120.5, 65, 20.5), 0) && fx.Spawned.Last() is HordeZombie,
            "horde: another crowded zone can form its own horde");

        fx = Night(); Store(fx, 20); fx.Core.Settings.MaxActiveZombies = 5;
        var pool2 = (ZombiePopulation)fx.Core.Population;
        check(pool2.TryReactivateAtZone(zone, at, 0) && fx.Spawned.Last() is not HordeZombie && pool2.DormantCount == 19,
            "horde: no horde without 10 free active slots (a single zombie wakes instead)");
        fx = Night(); Store(fx, 20); fx.Core.Settings.DormantReactivationPerZonePerDay = 5;
        var pool3 = (ZombiePopulation)fx.Core.Population;
        check(pool3.TryReactivateAtZone(zone, at, 0) && fx.Spawned.Last() is not HordeZombie,
            "horde: a per-zone daily wake limit below 10 prevents hordes");
        fx = Night(); Store(fx, 20); fx.Core.Settings.HordeEntityEnabled = false;
        var pool4 = (ZombiePopulation)fx.Core.Population;
        check(pool4.TryReactivateAtZone(zone, at, 0) && fx.Spawned.Last() is not HordeZombie && pool4.DormantCount == 19,
            "horde: disabled keeps today's one-by-one wakes");
        fx = Night(); Store(fx, 20); fx.Core.SetSpawnsPaused(true);
        var pool5 = (ZombiePopulation)fx.Core.Population;
        check(!pool5.TryReactivateAtZone(zone, at, 0) && pool5.DormantCount == 20 && fx.Spawned.Count == 0,
            "horde: paused spawns wake nothing and keep storage");
        fx = Night(); Store(fx, 20); fx.Blocked = true;
        var pool6 = (ZombiePopulation)fx.Core.Population;
        pool6.TryReactivateAtZone(zone, at, 0);
        check(!fx.Spawned.Any(e => e is HordeZombie) && pool6.DormantCount >= 19,
            "horde: no room for the crowd means no horde and no lost storage");
        fx = Night(); Store(fx, 15); fx.Day = .5; // noon, no storm
        var pool7 = (ZombiePopulation)fx.Core.Population;
        check(!pool7.TryReactivateAtZone(zone, at, 0) && pool7.DormantCount == 15, "horde: forms only when stored zombies may wake (night)");

        // ---- bodies fall, cap slots free up, damage drops
        check(horde.ApplyHealth(155, 200) == 2 && horde.MembersAlive == 8, "horde: 45 damage drops two bodies");
        fx = Night(); Store(fx, 15);
        ((ZombiePopulation)fx.Core.Population).TryReactivateAtZone(zone, at, 0);
        var live = (HordeZombie)fx.Spawned.Last();
        live.ApplyHealth(155, 200);
        check(fx.Core.ActiveZombieCount == 8, "horde: fallen bodies free their active slots");
        check(live.ApplyHealth(200, 200) == 0 && live.MembersAlive == 8, "horde: bodies never come back");
        check(Math.Abs((float)Call(live, "MeleeDamage") - 3.2f) < 1e-5, "horde: 8 bodies hit for 3.2");
        check(Math.Abs((double)typeof(Zombie).GetProperty("MeleeReachSquared", Hidden)!.GetValue(live)! - 6.25) < 1e-9,
            "horde: reaches 2.5 blocks from its centre");
        check((double)typeof(Zombie).GetProperty("StrikeChance", Hidden)!.GetValue(live)! == fx.Core.Settings.HordeBlockBreakChance,
            "horde: strikes walls like a horde-night zombie");
        check(Math.Abs((float)typeof(Zombie).GetProperty("VariantSpeedMultiplier", Hidden)!.GetValue(live)! - .8f) < 1e-6,
            "horde: walks at 0.8x zombie speed");
        check(!live.IsAlpha && live.VariantKind == ZombieVariant.Normal, "horde: its hits count as ordinary zombie bites");

        // ---- settling back into storage
        var poolS = (ZombiePopulation)fx.Core.Population;
        long beforeSettle = poolS.DormantCount;
        live.Pos.SetPos(20, 65, 20);
        poolS.OnDespawn(live, new EntityDespawnData { Reason = EnumDespawnReason.Expire });
        poolS.OnDespawn(live, new EntityDespawnData { Reason = EnumDespawnReason.Expire });
        check(poolS.DormantCount == beforeSettle + 8 && poolS.VerifyDormantCount(), "horde: settling returns its 8 standing bodies to storage, once");
        fx.Core.UntrackActiveZombie(live);
        check(fx.Core.ActiveZombieCount == 0 && fx.Core.ActiveHordeCount == 0, "horde: settled horde frees its slots");
        var removed = new HordeZombie(); removed.WatchedAttributes.SetInt(HordeZombie.MembersKey, 10);
        removed.Pos.SetPos(20, 65, 20);
        poolS.OnDespawn(removed, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
        check(poolS.DormantCount == beforeSettle + 8, "horde: removed (not expired) hordes return nothing");
        var dead = new HordeZombie(); dead.WatchedAttributes.SetInt(HordeZombie.MembersKey, 10);
        dead.ApplyHealth(0, 200);
        check(dead.MembersAlive == 0 && dead.StoredCount == 0, "horde: a killed horde has nothing left to store");

        // ---- admin spawn
        fx = Night();
        check((bool)Call(fx.Core, "TrySpawnHordeNear", new Vec3d(0, 65, 0), 0) && fx.Spawned.Last() is HordeZombie,
            "/zombiespawn horde spawns a test horde");
        check(((ZombiePopulation)fx.Core.Population).DormantCount == 0, "/zombiespawn horde does not take from storage");
    }
}
